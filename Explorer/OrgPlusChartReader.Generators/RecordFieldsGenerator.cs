using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OrgPlusChartReader.Generators;

/// <summary>
/// Writes the field properties of each record class. A record declares a field as a partial property with an attribute
/// that gives its offset and how it is stored, such as <c>[U16(2)] public partial BoxType Type { get; set; }</c>; this
/// generator writes the property's body, which reads and writes the payload at that offset. For each record it also
/// writes <c>FieldsEnd</c>, the length the fixed fields need, which the record's constructor checks, and
/// <c>Properties</c>, every public property with its value, so tools can list a record's fields without reflection.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RecordFieldsGenerator : IIncrementalGenerator
{
    private const string RecordBase = "OrgPlusChartReader.OrganizationChartRecord";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var classes = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax c && c.Modifiers.Any(SyntaxKind.PartialKeyword),
                static (syntax, token) => syntax.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)syntax.Node, token))
            .Where(static symbol => symbol is not null && IsRecord(symbol))
            .Select(static (symbol, _) => Generate(symbol!))
            .Collect();

        context.RegisterSourceOutput(classes, static (output, sources) =>
        {
            var written = new HashSet<string>();
            foreach (var (name, source, diagnostics) in sources)
            {
                foreach (var diagnostic in diagnostics)
                {
                    output.ReportDiagnostic(diagnostic);
                }

                // A class declared in several parts is seen once for each.
                if (written.Add(name))
                {
                    output.AddSource(name + ".Fields.g.cs", source);
                }
            }
        });
    }

    private static bool IsRecord(INamedTypeSymbol symbol)
    {
        for (var type = symbol.BaseType; type is not null; type = type.BaseType)
        {
            if (type.ToDisplayString() == RecordBase)
            {
                return true;
            }
        }

        return false;
    }

    private static readonly DiagnosticDescriptor s_unsupported = new(
        "OPX001", "Unsupported record field", "{0}", "OrgPlusChartReader.Generators", DiagnosticSeverity.Error, true);

    private static (string Name, string Source, ImmutableArray<Diagnostic> Diagnostics) Generate(INamedTypeSymbol type)
    {
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var properties = type.GetMembers().OfType<IPropertySymbol>()
            .Where(p => !p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public)
            .OrderBy(p => p.Locations.FirstOrDefault()?.SourceTree?.FilePath)
            .ThenBy(p => p.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0)
            .ToList();

        var body = new StringBuilder();
        int fieldsEnd = 0;
        foreach (var property in properties)
        {
            var field = property.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "OrgPlusChartReader"
                && Storage.ContainsKey(a.AttributeClass.Name));
            if (field is null)
            {
                continue;
            }

            if (!property.IsPartialDefinition)
            {
                diagnostics.Add(Diagnostic.Create(s_unsupported, property.Locations.FirstOrDefault(),
                    $"{type.Name}.{property.Name} has a field attribute but isn't a partial property declaration"));
                continue;
            }

            if (Accessors(property, field, out int end, out string? error) is { } accessors)
            {
                body.Append("    public partial ").Append(property.Type.ToDisplayString()).Append(' ').Append(property.Name)
                    .Append(" { ").Append(accessors).AppendLine(" }").AppendLine();
                fieldsEnd = System.Math.Max(fieldsEnd, end);
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(s_unsupported, property.Locations.FirstOrDefault(), $"{type.Name}.{property.Name}: {error}"));
            }
        }

        if (fieldsEnd > 0)
        {
            body.Append("    protected override int FieldsEnd => ").Append(fieldsEnd).AppendLine(";").AppendLine();
        }

        body.AppendLine("    public override global::System.Collections.Generic.IReadOnlyList<global::OrgPlusChartReader.RecordProperty> Properties =>");
        body.AppendLine("    [");
        foreach (var property in properties)
        {
            string typeName = property.Type.ToDisplayString();
            bool hex = property.GetAttributes().Any(a => a.AttributeClass?.Name == "TypeConverterAttribute"
                && a.ConstructorArguments.FirstOrDefault().Value is ITypeSymbol converter && converter.Name == "HexTypeConverter");
            string set = property.SetMethod is { DeclaredAccessibility: Accessibility.Public }
                ? $"static (r, v) => (({type.Name})r).{property.Name} = ({typeName})v!"
                : "null";
            body.Append("        new(\"").Append(property.Name).Append("\", this, static r => ((").Append(type.Name).Append(")r).")
                .Append(property.Name).Append(", ").Append(hex ? "true" : "false").Append(", ").Append(set).AppendLine("),");
        }

        body.AppendLine("    ];");

        string ns = type.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {type.ContainingNamespace.ToDisplayString()};\n\n";
        string source = $"// <auto-generated/>\n#nullable enable\n\n{ns}partial class {type.Name}\n{{\n{body.ToString().TrimEnd()}\n}}\n";
        return (type.ToDisplayString(), source, diagnostics.ToImmutable());
    }

    // Each field attribute: the payload's C# type, its size in bytes (0 for text that runs on), and its read and write
    // methods on the record base.
    private static readonly Dictionary<string, (string Type, int Size, string Read, string Write)> Storage = new()
    {
        ["U8Attribute"] = ("byte", 1, "ReadByte", "WriteByte"),
        ["U16Attribute"] = ("ushort", 2, "ReadUInt16", "WriteUInt16"),
        ["I16Attribute"] = ("short", 2, "ReadInt16", "WriteInt16"),
        ["U32Attribute"] = ("uint", 4, "ReadUInt32", "WriteUInt32"),
        ["I32Attribute"] = ("int", 4, "ReadInt32", "WriteInt32"),
        ["I64Attribute"] = ("long", 8, "ReadInt64", "WriteInt64"),
        ["F64Attribute"] = ("double", 8, "ReadDouble", "WriteDouble"),
        ["RbgAttribute"] = ("System.Drawing.Color", 4, "ReadColor", "WriteColor"),
        ["RgbAttribute"] = ("System.Drawing.Color", 3, "ReadRgbColor", "WriteRgbColor"),
        ["TextAttribute"] = ("string", 0, "", ""),
        ["CTextAttribute"] = ("string", 0, "", ""),
        ["TextToEndAttribute"] = ("string", 0, "", ""),
    };

    // The body of a field's property: "get => …; set => …;", and the end of the bytes it takes.
    private static string? Accessors(IPropertySymbol property, AttributeData field, out int end, out string? error)
    {
        error = null;
        string kind = field.AttributeClass!.Name;
        var (storage, size, read, write) = Storage[kind];
        int offset = (int)field.ConstructorArguments[0].Value!;
        string name = property.Name;
        var type = property.Type;
        string typeName = type.ToDisplayString();
        bool settable = property.SetMethod is not null;
        end = offset + size;

        string get, set;
        switch (kind)
        {
            case "TextAttribute":
                int length = (int)field.ConstructorArguments[1].Value!;
                end = offset + length;
                get = $"ReadString({offset}, {length})";
                set = $"WriteString({offset}, {length}, value)";
                break;
            case "CTextAttribute":
                get = $"ReadNullTerminatedString({offset}, out _)";
                set = $"WriteNullTerminatedString({offset}, value)";
                break;
            case "TextToEndAttribute":
                get = $"ReadString({offset}, RecordSize - {offset})";
                set = $"WriteStringToEnd({offset}, value, terminate: true)";
                break;
            case "RbgAttribute":
            case "RgbAttribute":
                get = $"{read}({offset})";
                set = $"{write}({offset}, value)";
                break;
            default:
                if (type.SpecialType == SpecialType.System_Boolean)
                {
                    // True when the stored value is nonzero, or with TrueWhen, when it is that value. A change writes 1 or
                    // 0, or TrueWhen and the other of 0 and 1; setting the value it has leaves the bytes as they are.
                    long when = field.NamedArguments.FirstOrDefault(a => a.Key == "TrueWhen").Value.Value is int w ? w : -1;
                    get = when < 0 ? $"{read}({offset}) != 0" : $"{read}({offset}) == {when}";
                    long on = when < 0 ? 1 : when, off = when == 0 ? 1 : 0;
                    return $"get => {get};" + (settable
                        ? $" set {{ if (value != {name}) {write}({offset}, value ? ({storage}){on} : ({storage}){off}); }}"
                        : "");
                }

                if (typeName == storage)
                {
                    get = $"{read}({offset})";
                    set = $"{write}({offset}, value)";
                }
                else if (type.TypeKind == TypeKind.Enum || type.SpecialType is SpecialType.System_Char or SpecialType.System_Byte
                    or SpecialType.System_UInt16 or SpecialType.System_Int16 or SpecialType.System_UInt32 or SpecialType.System_Int32
                    or SpecialType.System_Int64 or SpecialType.System_UInt64)
                {
                    // A value that the stored type holds differently: an enum, or a signed reading of an unsigned field.
                    get = $"({typeName}){read}({offset})";
                    set = type.SpecialType == SpecialType.System_Char
                        ? $"{write}({offset}, checked(({storage})value))"
                        : $"{write}({offset}, unchecked(({storage})value))";
                }
                else
                {
                    error = $"a {typeName} can't be stored as {kind.Replace("Attribute", "")}";
                    return null;
                }

                break;
        }

        return settable ? $"get => {get}; set => {set};" : $"get => {get};";
    }
}

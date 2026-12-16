// Decompiles ORGCHART.EXE's layout routines into one C file each, with the layout's structures applied.
//
// Arguments: the routines file (one address per line), the output folder, and optionally layout.h and names.txt
// from this folder. layout.h declares the structures. names.txt names routines, gives their signatures and types
// their variables:
//
//   0x4379c0 BoxEntry *EntryOf(Group *group, int index);    a routine's signature (and so its name)
//   0x421e72 local_20 group Group *                         a variable of a routine: new name, then type
//
// Run by `python -m orgharness.layout decompile` (Harness/orgharness/layout.py).
import ghidra.app.script.GhidraScript;
import ghidra.app.cmd.function.ApplyFunctionSignatureCmd;
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.decompiler.*;
import ghidra.app.util.cparser.C.CParser;
import ghidra.program.model.address.*;
import ghidra.program.model.data.*;
import ghidra.program.model.listing.*;
import ghidra.program.model.pcode.*;
import ghidra.program.model.symbol.SourceType;
import java.io.*;
import java.nio.file.*;
import java.util.*;

public class Decomp extends GhidraScript {
    private DecompInterface decompiler;

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        List<String> routines = Files.readAllLines(Paths.get(args[0]));
        File outDir = new File(args[1]);
        outDir.mkdirs();
        decompiler = new DecompInterface();
        decompiler.openProgram(currentProgram);

        for (String a : routines) {
            if (!a.isBlank()) {
                functionAt(a.trim());
            }
        }

        if (args.length > 3) {
            DataTypeManager dtm = currentProgram.getDataTypeManager();
            CParser parser = new CParser(dtm, true, null);
            parser.parse(new FileInputStream(args[2]));
            Map<String, Map<String, String[]>> variables = new HashMap<>();
            for (String line : Files.readAllLines(Paths.get(args[3]))) {
                line = line.strip();
                if (line.isEmpty() || line.startsWith("#")) {
                    continue;
                }
                String[] parts = line.split("\\s+", 2);
                Function f = functionAt(parts[0]);
                if (parts[1].endsWith(";")) {
                    DataType sig = parser.parse(parts[1]);
                    if (sig instanceof FunctionDefinition def) {
                        new ApplyFunctionSignatureCmd(f.getEntryPoint(), def, SourceType.USER_DEFINED).applyTo(currentProgram);
                    }
                } else {
                    String[] v = parts[1].split("\\s+", 3);
                    variables.computeIfAbsent(parts[0], k -> new HashMap<>()).put(v[0], new String[] { v[1], v[2] });
                }
            }
            for (var e : variables.entrySet()) {
                retype(functionAt(e.getKey()), e.getValue(), parser);
            }
        }

        for (String a : routines) {
            if (a.isBlank()) {
                continue;
            }
            Function f = functionAt(a.trim());
            DecompileResults r = decompiler.decompileFunction(f, 300, monitor);
            String c = r.decompileCompleted() ? r.getDecompiledFunction().getC() : ("// failed: " + r.getErrorMessage());
            Files.write(new File(outDir, String.format("%08x.c", f.getEntryPoint().getOffset())).toPath(), c.getBytes());
        }
        println("decompiled " + routines.size());
    }

    private Function functionAt(String address) throws Exception {
        Address at = toAddr(Long.parseLong(address.replace("0x", ""), 16));
        Function f = getFunctionAt(at);
        if (f == null) {
            new CreateFunctionCmd(at).applyTo(currentProgram);
            f = getFunctionAt(at);
        }
        return f;
    }

    // Renames and retypes the variables a routine's decompilation calls by the given names.
    private void retype(Function f, Map<String, String[]> wanted, CParser parser) throws Exception {
        DecompileResults r = decompiler.decompileFunction(f, 300, monitor);
        HighFunction hf = r.getHighFunction();
        HighFunctionDBUtil.commitParamsToDatabase(hf, true, HighFunctionDBUtil.ReturnCommitOption.NO_COMMIT, SourceType.USER_DEFINED);
        r = decompiler.decompileFunction(f, 300, monitor);
        hf = r.getHighFunction();
        Iterator<HighSymbol> symbols = hf.getLocalSymbolMap().getSymbols();
        while (symbols.hasNext()) {
            HighSymbol s = symbols.next();
            String[] to = wanted.get(s.getName());
            if (to != null) {
                DataType type = parseType(to[1]);
                HighFunctionDBUtil.updateDBVariable(s, to[0], type, SourceType.USER_DEFINED);
            }
        }
    }

    private DataType parseType(String text) throws Exception {
        text = text.strip();
        int pointers = 0;
        while (text.endsWith("*")) {
            pointers++;
            text = text.substring(0, text.length() - 1).strip();
        }
        DataTypeManager dtm = currentProgram.getDataTypeManager();
        DataType base = dtm.getDataType(new CategoryPath("/"), text);
        if (base == null) {
            List<DataType> found = new ArrayList<>();
            dtm.findDataTypes(text, found);
            base = found.isEmpty() ? null : found.get(0);
        }
        if (base == null) {
            throw new IllegalArgumentException("no type " + text);
        }
        DataType t = base;
        for (int i = 0; i < pointers; i++) {
            t = new PointerDataType(t, dtm);
        }
        return t;
    }
}

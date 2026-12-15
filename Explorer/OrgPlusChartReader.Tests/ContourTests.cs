using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks each contour operation against the program's own routine: Data/contours.json holds calls of them,
/// recorded as the program laid out the generated samples and random trees and made directly on random contours,
/// with what each left (made by Harness/orgharness/contours.py).
/// </summary>
public class ContourTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "contours.json"));
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Theory]
    [InlineData("clearance")]
    [InlineData("merge")]
    [InlineData("start")]
    [InlineData("clear")]
    [InlineData("insertStep")]
    [InlineData("dropFirst")]
    [InlineData("outline")]
    public void MatchesTheProgram(string op)
    {
        var failures = new List<string>();
        int count = 0;
        foreach (var c in s_cases.Value)
        {
            if (c.GetProperty("op").GetString() != op)
            {
                continue;
            }

            count++;
            string? failure = Run(op, c);
            if (failure is not null && failures.Count < 10)
            {
                failures.Add(failure + "\n  case: " + c.GetRawText());
            }
            else if (failure is not null)
            {
                failures.Add("…");
            }
        }

        Assert.True(count > 0, $"no {op} cases");
        Assert.True(failures.Count == 0, $"{failures.Count} of {count} {op} cases differ:\n" + string.Join("\n", failures.Take(10)));
    }

    private static string? Run(string op, JsonElement c)
    {
        int depth = c.GetProperty("depth").GetInt32();
        Step[] rowSteps = Steps(c.GetProperty("row"));
        var row = new Contour(rowSteps, depth);
        switch (op)
        {
            case "clearance":
            {
                var next = new Contour(Steps(c.GetProperty("next")), c.GetProperty("nextDepth").GetInt32());
                int got = row.Clearance(next, c.GetProperty("offset").GetInt32());
                int want = c.GetProperty("result").GetInt32();
                return got == want ? null : $"clearance {got}, the program {want}";
            }
            case "merge":
            case "start":
            {
                var next = new Contour(Steps(c.GetProperty("next")), c.GetProperty("nextDepth").GetInt32());
                if (op == "merge")
                {
                    row.Merge(next, c.GetProperty("offset").GetInt32());
                }
                else
                {
                    row.Start(next, c.GetProperty("offset").GetInt32());
                }

                break;
            }
            case "clear":
                row.Clear();
                break;
            case "insertStep":
                Assert.Equal(depth + 6, c.GetProperty("room").GetInt32());
                row.InsertStep();
                break;
            case "dropFirst":
                row.DropFirstStep();
                break;
            case "outline":
            {
                var (left, top, right, bottom) = row.Outline(c.GetProperty("lineY").GetInt32());
                int[] want = c.GetProperty("result").EnumerateArray().Select(e => e.GetInt32()).ToArray();
                int[] got = [left, top, right, bottom];
                return got.SequenceEqual(want) ? null : $"outline [{string.Join(", ", got)}], the program [{string.Join(", ", want)}]";
            }
        }

        int[] after = c.GetProperty("after").EnumerateArray().Select(e => e.GetInt32()).ToArray();
        int[] result = rowSteps.SelectMany(s => new[] { s.Height, s.Reach }).ToArray();
        int first = Enumerable.Range(0, after.Length).FirstOrDefault(i => after[i] != result[i], -1);
        return first < 0 ? null : $"{op}: integer {first} is {result[first]}, the program left {after[first]}\n  ours:    [{string.Join(", ", result)}]\n  program: [{string.Join(", ", after)}]";
    }

    private static Step[] Steps(JsonElement values)
    {
        int[] v = values.EnumerateArray().Select(e => e.GetInt32()).ToArray();
        var steps = new Step[v.Length / 2];
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i] = new Step(v[2 * i], v[2 * i + 1]);
        }

        return steps;
    }
}

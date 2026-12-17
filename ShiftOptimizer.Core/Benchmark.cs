using System.Globalization;
using System.Text;

namespace ShiftOptimizer.Core;
public sealed record BenchmarkRow(int Employees, ObjectiveKind Goal, SolveResult Result);
public static class Benchmark
{
    public static IEnumerable<BenchmarkRow> Run(int[] sizes, int timeLimit = 15)
    {
        foreach (int n in sizes)
        {
            var original = DemoFactory.Create(n);
            var input = original with { Rules = original.Rules with { TimeLimitSeconds = timeLimit } };
            foreach (var goal in Enum.GetValues<ObjectiveKind>())
                yield return new(n, goal, new ScheduleOptimizer().Solve(input, goal));
        }
    }
    public static string[] Headers => ["Служители", "Цел", "Solver", "Статус", "Променливи", "Ограничения", "Модел ms", "Решаване ms", "Общо ms", "Целева стойност", "Граница", "Разход EUR", "Часове", "Разлика часове", "Предпочитания %", "Покритие %"];
    public static object?[] Cells(BenchmarkRow row)
    {
        var r = row.Result; var m = r.Metrics;
        return [row.Employees,Week.Goal(row.Goal),r.Solver,r.State,r.VariableCount,r.ConstraintCount,Math.Round(r.BuildMs,3),Math.Round(r.SolveMs,3),Math.Round(r.TotalMs,3),r.Objective,r.BestBound,m?.Cost,m?.TotalHours,m?.Spread,m is null ? null : Math.Round(m.PreferencePercent,2),m is null ? null : Math.Round(m.CoveragePercent,2)];
    }
    public static void SaveCsv(string path, IEnumerable<BenchmarkRow> rows)
    {
        static string Escape(object? value) => "\"" + (Convert.ToString(value,CultureInfo.InvariantCulture) ?? "").Replace("\"","\"\"") + "\"";
        using var writer = new StreamWriter(path,false,new UTF8Encoding(true));
        writer.WriteLine(string.Join(";",Headers.Select(Escape)));
        foreach (var row in rows) writer.WriteLine(string.Join(";",Cells(row).Select(Escape)));
    }
}

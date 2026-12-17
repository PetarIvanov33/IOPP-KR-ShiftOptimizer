namespace ShiftOptimizer.Core;

public static class DemoFactory
{
    // Fixed seed; demand derived from a known feasible roster, not from optimization.
    public static Scenario Create(int count)
    {
        if (count is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(count));
        var random = new Random(2026 + count);
        var employees = new List<Employee>();
        var prefs = new List<Preference>();
        var witness = new List<Assignment>();
        for (int i = 0; i < count; i++)
        {
            string id = $"E{i + 1:D3}";
            int home = i % 3, rest = (i / 3 + home * 2) % 6;
            bool senior = i % 4 != 3;
            employees.Add(new(id, $"Служител {i + 1:D2}", senior ? "Обслужване, Отговорник" : "Обслужване", 8 + random.Next(0, 15) / 2m, 40));
            int extraOff = i % 3 == 0 ? Enumerable.Range(0, 7).First(d => d != rest && d != rest + 1) : -1;
            for (int d = 0; d < 7; d++)
            {
                int[] scores = [random.Next(0, 5), random.Next(0, 5), random.Next(0, 5)];
                scores[home] = random.Next(3, 6);
                if (d == rest || d == rest + 1 || d == extraOff)
                {
                    if (random.Next(3) == 0) Array.Fill(scores, -1);
                    else if (random.Next(2) == 0) Array.Fill(scores, 1);
                }
                else witness.Add(new(id, d, home));
                prefs.Add(new(id, d, scores[0], scores[1], scores[2]));
            }
        }
        var map = employees.ToDictionary(e => e.Id);
        var coverage = new List<Coverage>();
        for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
        {
            var slots = witness.Where(a => a.Day == d && a.Shift == s).ToList();
            int skilled = slots.Count(a => map[a.EmployeeId].HasSkill("Отговорник"));
            coverage.Add(new(d, s, slots.Count, "Отговорник", Math.Min(skilled, 1)));
        }
        return new(employees, coverage, prefs, new());
    }
}

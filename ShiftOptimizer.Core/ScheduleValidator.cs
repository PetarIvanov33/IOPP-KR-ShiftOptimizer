namespace ShiftOptimizer.Core;

// Independent check of a returned roster; no calls to the solver.
public static class ScheduleValidator
{
    public static List<string> Check(Scenario input, IReadOnlyList<Assignment> assignments)
    {
        var errors = new List<string>();
        var employeeMap = input.Employees.ToDictionary(e => e.Id);
        var preferences = input.PreferenceMap();
        if (assignments.Any(a => !employeeMap.ContainsKey(a.EmployeeId) || a.Day is < 0 or > 6 || a.Shift is < 0 or > 2))
        { errors.Add("Невалидно назначение."); return errors; }
        foreach (var c in input.Coverage)
        {
            var actual = assignments.Where(a => a.Day == c.Day && a.Shift == c.Shift).ToList();
            if (actual.Count != c.Count || actual.Count(a => employeeMap[a.EmployeeId].HasSkill(c.Skill)) < c.SkilledCount)
                errors.Add($"Покритие: {Week.Days[c.Day]}, {Week.Shifts[c.Shift]}.");
        }
        foreach (var e in input.Employees)
        {
            var actual = assignments.Where(a => a.EmployeeId == e.Id).OrderBy(a => Week.Start(a.Day, a.Shift)).ToList();
            var days = actual.Select(a => a.Day).ToHashSet();
            if (days.Count != actual.Count) errors.Add($"Повече от една смяна на ден: {e.Id}.");
            if (actual.Count * Week.Hours > Math.Min(e.MaxHours, input.Rules.MaxWeeklyHours)) errors.Add($"Максимални часове: {e.Id}.");
            foreach (var a in actual)
                if (preferences.TryGetValue((e.Id, a.Day), out var p) && p.Score(a.Shift) < 0) errors.Add($"Недостъпност: {e.Id}.");
            for (int i = 1; i < actual.Count; i++)
                if (Week.Start(actual[i].Day, actual[i].Shift) - Week.Start(actual[i-1].Day, actual[i-1].Shift) - Week.Hours < input.Rules.MinRestHours)
                    errors.Add($"Междусменна почивка: {e.Id}.");
            int run = 0;
            for (int d = 0; d < 7; d++) { run = days.Contains(d) ? run + 1 : 0; if (run > input.Rules.MaxConsecutiveDays) errors.Add($"Последователни дни: {e.Id}."); }
            if (input.Rules.RequireTwoDaysOff && !Enumerable.Range(0, 6).Any(d => !days.Contains(d) && !days.Contains(d + 1))) errors.Add($"Два поредни почивни дни: {e.Id}.");
        }
        return errors;
    }
    public static Metrics Measure(Scenario input, IReadOnlyList<Assignment> assignments)
    {
        var employees = input.Employees.ToDictionary(e => e.Id);
        var prefs = input.PreferenceMap();
        var hours = input.Employees.Select(e => assignments.Count(a => a.EmployeeId == e.Id) * Week.Hours).ToArray();
        var scores = assignments.Select(a => prefs.TryGetValue((a.EmployeeId, a.Day), out var p) ? p.Score(a.Shift) : 3).ToArray();
        return new(assignments.Sum(a => employees[a.EmployeeId].HourlyRate * Week.Hours), hours.Sum(), hours.Min(), hours.Max(), scores.Sum(), 5 * scores.Length,
                   scores.Count(s => s >= 4), assignments.Count, input.Coverage.Sum(c => c.Count));
    }
}

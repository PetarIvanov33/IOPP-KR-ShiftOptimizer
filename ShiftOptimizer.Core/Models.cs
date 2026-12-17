using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShiftOptimizer.Core;

public enum ObjectiveKind { Cost, Balance, Preferences }
public enum SolveState { Optimal, Feasible, Infeasible, NotSolved, Error }

public static class Week
{
    public static readonly string[] Days = ["Пон", "Вто", "Сря", "Чет", "Пет", "Съб", "Нед"];
    public static readonly string[] Shifts = ["Сутрешна", "Следобедна", "Нощна"];
    public static readonly string[] Times = ["06:00–14:00", "14:00–22:00", "22:00–06:00"];
    public static readonly string[] Codes = ["С", "Д", "Н"];
    public const int Hours = 8;
    public static int Start(int day, int shift) => day * 24 + 6 + shift * 8;
    public static string Goal(ObjectiveKind goal) => goal switch
    {
        ObjectiveKind.Cost => "Минимални разходи",
        ObjectiveKind.Balance => "Равномерно натоварване",
        _ => "Максимални предпочитания"
    };
}

public sealed record Employee(string Id, string Name, string Skills, decimal HourlyRate, int MaxHours)
{
    public bool HasSkill(string skill) => string.IsNullOrWhiteSpace(skill) ||
        Skills.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
              .Contains(skill.Trim(), StringComparer.OrdinalIgnoreCase);
}
public sealed record Coverage(int Day, int Shift, int Count, string Skill, int SkilledCount);
// -1 = unavailable; 0..5 = preference strength; missing rows use neutral score 3.
public sealed record Preference(string EmployeeId, int Day, int Morning, int Afternoon, int Night)
{
    public int Score(int shift) => shift switch { 0 => Morning, 1 => Afternoon, _ => Night };
}
public sealed record Rules(int MaxWeeklyHours = 40, int MinRestHours = 12,
                           int MaxConsecutiveDays = 5, bool RequireTwoDaysOff = true, int TimeLimitSeconds = 15);
public sealed record Scenario(List<Employee> Employees, List<Coverage> Coverage, List<Preference> Preferences, Rules Rules)
{
    public Dictionary<(string, int), Preference> PreferenceMap() => Preferences.ToDictionary(p => (p.EmployeeId, p.Day));
    public void Validate()
    {
        if (Employees is null || Coverage is null || Preferences is null || Rules is null)
            throw new ArgumentException("Липсва раздел от входните данни.");
        if (Employees.Count is < 1 or > 200) throw new ArgumentException("Въведете между 1 и 200 служители.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in Employees)
        {
            if (e is null || string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Name) || e.Skills is null || !ids.Add(e.Id))
                throw new ArgumentException("Всеки служител трябва да има уникален ID, име и поле за умения.");
            if (e.HourlyRate < 0 || e.HourlyRate > 10000 || e.MaxHours is < 0 or > 56)
                throw new ArgumentException($"Невалидна ставка или часове за {e.Name}.");
        }
        if (Coverage.Count != 21 || Coverage.Any(c => c is null || c.Day is < 0 or > 6 || c.Shift is < 0 or > 2 || c.Count < 0 || c.Count > 200 || c.Skill is null || c.SkilledCount < 0 || c.SkilledCount > c.Count || (c.SkilledCount > 0 && string.IsNullOrWhiteSpace(c.Skill))) ||
            Coverage.Select(c => (c.Day, c.Shift)).Distinct().Count() != 21)
            throw new ArgumentException("Нужни са точно 21 уникални реда за покритие (7 дни × 3 смени), с валиден общ и квалифициран брой.");
        if (Preferences.Any(p => p is null || !ids.Contains(p.EmployeeId) || p.Day is < 0 or > 6 || Enumerable.Range(0, 3).Any(s => p.Score(s) is < -1 or > 5)) ||
            Preferences.Select(p => (p.EmployeeId, p.Day)).Distinct().Count() != Preferences.Count)
            throw new ArgumentException("Невалидни предпочитания: ID, ден 1–7 и оценки -1 до 5; без дублирани редове.");
        if (Rules.MaxWeeklyHours is < 0 or > 56 || Rules.MinRestHours is < 0 or > 48 || Rules.MaxConsecutiveDays is < 1 or > 7 || Rules.TimeLimitSeconds is < 1 or > 120)
            throw new ArgumentException("Невалидни ограничения или лимит за решаване.");
    }
}
public sealed record Assignment(string EmployeeId, int Day, int Shift);
public sealed record Metrics(decimal Cost, int TotalHours, int MinHours, int MaxHours, int PreferencePoints, int PreferenceMaximum,
                             int PreferredAssignments, int AssignmentCount, int RequiredSlots)
{
    public int Spread => MaxHours - MinHours;
    public double PreferencePercent => PreferenceMaximum == 0 ? 100 : 100.0 * PreferencePoints / PreferenceMaximum;
    public double CoveragePercent => RequiredSlots == 0 ? 100 : 100.0 * AssignmentCount / RequiredSlots;
}
public sealed record SolveResult(SolveState State, string Solver, double BuildMs, double SolveMs, double TotalMs,
    double? Objective, double? BestBound, int VariableCount, int ConstraintCount,
    List<Assignment> Assignments, Metrics? Metrics, string Message)
{
    [JsonIgnore] public bool HasSchedule => State is SolveState.Optimal or SolveState.Feasible;
}
public static class ScenarioFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static void Save(string path, Scenario scenario)
    {
        scenario.Validate(); File.WriteAllText(path, JsonSerializer.Serialize(scenario, Options));
    }
    public static Scenario Load(string path)
    {
        var result = JsonSerializer.Deserialize<Scenario>(File.ReadAllText(path), Options) ?? throw new ArgumentException("Празен JSON.");
        result.Validate(); return result;
    }
}

using System.Diagnostics;
using Google.OrTools.LinearSolver;

namespace ShiftOptimizer.Core;

public sealed class ScheduleOptimizer
{
    public SolveResult Solve(Scenario input, ObjectiveKind goal)
    {
        input.Validate();
        var timer = Stopwatch.StartNew();
        string backend = "CBC";
        var solver = Solver.CreateSolver("CBC");
        if (solver is null) { backend = "SCIP"; solver = Solver.CreateSolver("SCIP"); }
        if (solver is null) throw new InvalidOperationException("Не е наличен CBC или SCIP. Проверете пакета Google.OrTools и x64 средата.");
        using (solver)
        {
            solver.SetTimeLimit(input.Rules.TimeLimitSeconds * 1000L);
            int n = input.Employees.Count;
            var prefs = input.PreferenceMap();
            var x = new Variable[n, 7, 3];
            var scores = new int[n, 7, 3];
            for (int i = 0; i < n; i++) for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
            {
                scores[i,d,s] = prefs.TryGetValue((input.Employees[i].Id,d), out var p) ? p.Score(s) : 3;
                x[i,d,s] = solver.MakeIntVar(0, scores[i,d,s] < 0 ? 0 : 1, $"x_{i}_{d}_{s}");
            }
            // Exactly the requested headcount, including at least the required skilled staff.
            foreach (var c in input.Coverage)
            {
                var total = solver.MakeConstraint(c.Count, c.Count, $"cover_{c.Day}_{c.Shift}");
                var skilled = solver.MakeConstraint(c.SkilledCount, n, $"skill_{c.Day}_{c.Shift}");
                for (int i = 0; i < n; i++)
                {
                    total.SetCoefficient(x[i,c.Day,c.Shift], 1);
                    if (input.Employees[i].HasSkill(c.Skill)) skilled.SetCoefficient(x[i,c.Day,c.Shift], 1);
                }
            }
            Variable? max = null, min = null;
            if (goal == ObjectiveKind.Balance)
            {
                max = solver.MakeIntVar(0, 56, "Hmax");
                min = solver.MakeIntVar(0, 56, "Hmin");
            }
            for (int i = 0; i < n; i++)
            {
                for (int d = 0; d < 7; d++)
                {
                    var daily = solver.MakeConstraint(0, 1, $"daily_{i}_{d}");
                    for (int s = 0; s < 3; s++) daily.SetCoefficient(x[i,d,s],1);
                }
                var weekly = solver.MakeConstraint(0, Math.Min(input.Employees[i].MaxHours, input.Rules.MaxWeeklyHours), $"weekly_{i}");
                for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++) weekly.SetCoefficient(x[i,d,s], Week.Hours);
                // Reject every pair of shifts on different days with insufficient elapsed rest.
                for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
                    for (int e = d + 1; e < 7; e++) for (int t = 0; t < 3; t++)
                        if (Week.Start(e,t) - Week.Start(d,s) - Week.Hours < input.Rules.MinRestHours)
                        {
                            var rest = solver.MakeConstraint(0, 1, $"rest_{i}_{d}_{s}_{e}_{t}");
                            rest.SetCoefficient(x[i,d,s],1); rest.SetCoefficient(x[i,e,t],1);
                        }
                int limit = input.Rules.MaxConsecutiveDays;
                for (int d = 0; d + limit < 7; d++)
                {
                    var run = solver.MakeConstraint(0, limit, $"run_{i}_{d}");
                    for (int e = d; e <= d + limit; e++) for (int s = 0; s < 3; s++) run.SetCoefficient(x[i,e,s],1);
                }
                if (input.Rules.RequireTwoDaysOff)
                {
                    var choose = solver.MakeConstraint(1, 6, $"off_pair_{i}");
                    for (int d = 0; d < 6; d++)
                    {
                        var off = solver.MakeIntVar(0,1,$"off_{i}_{d}");
                        choose.SetCoefficient(off,1);
                        for (int e = d; e <= d + 1; e++)
                        {
                            var link = solver.MakeConstraint(0,1,$"off_link_{i}_{d}_{e}");
                            link.SetCoefficient(off,1);
                            for (int s = 0; s < 3; s++) link.SetCoefficient(x[i,e,s],1);
                        }
                    }
                }
                if (max is not null && min is not null)
                {
                    var upper = solver.MakeConstraint(double.NegativeInfinity,0,$"balance_upper_{i}");
                    var lower = solver.MakeConstraint(0,double.PositiveInfinity,$"balance_lower_{i}");
                    upper.SetCoefficient(max,-1); lower.SetCoefficient(min,-1);
                    for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
                    { upper.SetCoefficient(x[i,d,s],Week.Hours); lower.SetCoefficient(x[i,d,s],Week.Hours); }
                }
            }
            var objective = solver.Objective();
            if (goal == ObjectiveKind.Balance)
            { objective.SetCoefficient(max!,1); objective.SetCoefficient(min!,-1); objective.SetMinimization(); }
            else
            {
                for (int i = 0; i < n; i++) for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
                    objective.SetCoefficient(x[i,d,s], goal == ObjectiveKind.Cost ? (double)input.Employees[i].HourlyRate * Week.Hours : Math.Max(0,scores[i,d,s]));
                if (goal == ObjectiveKind.Cost) objective.SetMinimization(); else objective.SetMaximization();
            }
            double build = timer.Elapsed.TotalMilliseconds;
            var solveTimer = Stopwatch.StartNew();
            var status = solver.Solve();
            solveTimer.Stop();
            var state = status switch
            {
                Solver.ResultStatus.OPTIMAL => SolveState.Optimal,
                Solver.ResultStatus.FEASIBLE => SolveState.Feasible,
                Solver.ResultStatus.INFEASIBLE => SolveState.Infeasible,
                Solver.ResultStatus.NOT_SOLVED => SolveState.NotSolved,
                _ => SolveState.Error
            };
            var assignments = new List<Assignment>();
            Metrics? metrics = null; double? value = null, bound = null;
            string message = state switch
            {
                SolveState.Optimal => "Намерено е доказано оптимално решение.",
                SolveState.Feasible => "Намерено е допустимо решение; оптималността не е доказана.",
                SolveState.Infeasible => "Няма допустимо разписание при зададените ограничения.",
                SolveState.NotSolved => "Решаващата програма не е върнала решение (възможен изтекъл лимит).",
                _ => $"Решаващата програма върна {status}."
            };
            if (state is SolveState.Optimal or SolveState.Feasible)
            {
                for (int i = 0; i < n; i++) for (int d = 0; d < 7; d++) for (int s = 0; s < 3; s++)
                    if (x[i,d,s].SolutionValue() > 0.5) assignments.Add(new(input.Employees[i].Id,d,s));
                var violations = ScheduleValidator.Check(input, assignments);
                if (violations.Count > 0) throw new InvalidOperationException("Грешка при проверка на разписанието: " + string.Join("; ",violations));
                metrics = ScheduleValidator.Measure(input,assignments);
                value = objective.Value();
                double b = objective.BestBound();
                if (double.IsFinite(b)) bound = b;
            }
            return new(state,backend,build,solveTimer.Elapsed.TotalMilliseconds,timer.Elapsed.TotalMilliseconds,value,bound,solver.NumVariables(),solver.NumConstraints(),assignments,metrics,message);
        }
    }
}

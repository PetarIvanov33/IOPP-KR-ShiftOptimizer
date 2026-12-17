using ShiftOptimizer.Core;
using System.Globalization;

// Self-contained executable test suite; returns a non-zero exit code on failure.
Console.OutputEncoding = System.Text.Encoding.UTF8;
int passed = 0, failed = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
void Test(string name, Action action)
{
    try { action(); passed++; Console.WriteLine($"PASS | {name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL | {name}: {ex.Message}"); }
}
Scenario Small(params Coverage[] demand)
{
    List<Employee> employees = [new("A","A","Lead",10,40), new("B","B","",20,40)];
    List<Coverage> all = [];
    for (int d=0;d<7;d++) for(int s=0;s<3;s++) all.Add(demand.FirstOrDefault(c=>c.Day==d&&c.Shift==s) ?? new(d,s,0,"",0));
    return new(employees,all,[new("A",0,1,1,1),new("B",0,5,5,5)],new());
}
SolveResult Solve(Scenario s,ObjectiveKind goal=ObjectiveKind.Cost)=>new ScheduleOptimizer().Solve(s,goal);
void Optimal(SolveResult r) => Check(r.State==SolveState.Optimal,"Expected OPTIMAL, got "+r.State);
Test("Minimum cost selects cheaper employee",()=>{
    var r=Solve(Small(new Coverage(0,0,1,"",0))); Optimal(r);
    Check(r.Assignments.Single().EmployeeId=="A" && r.Metrics!.Cost==80m,"Expected A / 80 EUR");
});
Test("Preferences select employee with score 5",()=>{
    var r=Solve(Small(new Coverage(0,0,1,"",0)),ObjectiveKind.Preferences); Optimal(r);
    Check(r.Assignments.Single().EmployeeId=="B" && r.Metrics!.PreferencePoints==5,"Expected B / 5 points");
});
Test("Balance distributes two shifts equally",()=>{
    var r=Solve(Small(new Coverage(0,0,1,"",0),new Coverage(1,0,1,"",0)),ObjectiveKind.Balance); Optimal(r);
    Check(r.Metrics!.Spread==0 && Math.Abs(r.Objective!.Value)<1e-6,"Expected zero spread");
});
Test("Skill constraint overrides preferences",()=>{
    var r=Solve(Small(new Coverage(0,0,1,"Lead",1)),ObjectiveKind.Preferences); Optimal(r);
    Check(r.Assignments.Single().EmployeeId=="A","Expected qualified A");
});
Test("Unavailable employee is not assigned",()=>{
    var s=Small(new Coverage(0,0,1,"",0)); s=s with {Preferences=[new("A",0,-1,-1,-1)]};
    var r=Solve(s); Optimal(r); Check(r.Assignments.Single().EmployeeId=="B","Expected B");
});
Test("Impossible coverage reports infeasibility",()=>{
    var r=Solve(Small(new Coverage(0,0,3,"",0))); Check(r.State==SolveState.Infeasible&&!r.HasSchedule,"Expected infeasible");
});
Test("Night-to-morning rest prevents assignment",()=>{
    var r=Solve(Small(new Coverage(0,2,1,"Lead",1),new Coverage(1,0,1,"Lead",1)));
    Check(r.State==SolveState.Infeasible,"Expected infeasible (0 hours rest)");
});
Test("Weekly cap is enforced",()=>{
    var s=Small(new Coverage(0,0,1,"Lead",1),new Coverage(1,0,1,"Lead",1)); s=s with {Rules=s.Rules with {MaxWeeklyHours=8}};
    Check(Solve(s).State==SolveState.Infeasible,"Expected infeasible");
});
Test("Consecutive days limit is enforced",()=>{
    var s=Small(new Coverage(0,0,1,"Lead",1),new Coverage(1,0,1,"Lead",1)); s=s with {Rules=s.Rules with {MaxConsecutiveDays=1}};
    Check(Solve(s).State==SolveState.Infeasible,"Expected infeasible");
});
Test("Two consecutive days off constraint",()=>{
    var s=Small(new Coverage(0,0,1,"Lead",1),new Coverage(2,0,1,"Lead",1),new Coverage(4,0,1,"Lead",1),new Coverage(6,0,1,"Lead",1));
    Check(Solve(s).State==SolveState.Infeasible,"Expected infeasible");
    s=s with {Rules=s.Rules with {RequireTwoDaysOff=false}}; Optimal(Solve(s));
});
Test("Independent validator rejects duplicate assignment",()=>{
    var s=Small(new Coverage(0,0,1,"",0),new Coverage(0,1,1,"",0));
    Check(ScheduleValidator.Check(s,[new("A",0,0),new("A",0,1)]).Count>0,"Expected violations");
});
Test("Zero demand",()=>{
    var r=Solve(Small(),ObjectiveKind.Balance); Optimal(r); Check(r.Assignments.Count==0&&r.Metrics!.TotalHours==0,"Expected empty roster");
});
Test("JSON round trip",()=>{
    var s=DemoFactory.Create(5); var file=Path.GetTempFileName();
    try { ScenarioFile.Save(file,s); var copy=ScenarioFile.Load(file); Check(s.Employees.SequenceEqual(copy.Employees)&&s.Coverage.SequenceEqual(copy.Coverage)&&s.Preferences.SequenceEqual(copy.Preferences)&&s.Rules==copy.Rules,"Round trip mismatch"); }
    finally {File.Delete(file);}
});
Test("Invalid preference row is rejected",()=>{
    var s=Small(); s.Preferences.Add(new("missing",0,0,0,0)); bool rejected=false;
    try{s.Validate();}catch(ArgumentException){rejected=true;} Check(rejected,"Expected validation exception");
});
var rows=new List<BenchmarkRow>();
if(args.Contains("--benchmark"))
{
    foreach(var row in Benchmark.Run([5,10,25,50]))
    {
        rows.Add(row);
        Test($"Benchmark {row.Employees} / {row.Goal}",()=>{
            var r=row.Result; Check(r.HasSchedule,"No schedule: "+r.State);
            Check(ScheduleValidator.Check(DemoFactory.Create(row.Employees),r.Assignments).Count==0,"Invalid roster");
            Check(r.Metrics!.CoveragePercent==100,"Coverage not 100%");
            if(r.State==SolveState.Optimal)
            {
                double metric=row.Goal switch {ObjectiveKind.Cost=>(double)r.Metrics.Cost,ObjectiveKind.Balance=>r.Metrics.Spread,_=>r.Metrics.PreferencePoints};
                Check(Math.Abs(r.Objective!.Value-metric)<1e-4,"Objective mismatch");
            }
        });
        Console.WriteLine($"     {row.Result.State} | {row.Result.SolveMs.ToString("F3",CultureInfo.InvariantCulture)} ms | objective = {row.Result.Objective}");
    }
    Benchmark.SaveCsv("benchmark.csv",rows);
    Console.WriteLine("CSV: "+Path.GetFullPath("benchmark.csv"));
}
Console.WriteLine($"\nPassed: {passed} | Failed: {failed}");
return failed==0?0:1;

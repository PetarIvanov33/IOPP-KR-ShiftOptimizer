using System.Globalization;
using System.Text;
using ShiftOptimizer.Core;

namespace ShiftOptimizer.WinForms;

public sealed class MainForm : Form
{
    private static readonly Color Ink = Color.FromArgb(25, 45, 65), Accent = Color.FromArgb(0, 105, 125), Pale = Color.FromArgb(240, 246, 249);
    private readonly DataGridView employees = Grid(), coverage = Grid(), preferences = Grid(), roster = Grid(false), results = Grid(false), detail = Grid(false);
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    private readonly ComboBox goal = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300, DropDownWidth = 340, Margin = new(3,5,8,2) };
    private readonly NumericUpDown demoSize = Number(1,200,10), maxHours = Number(0,56,40), minRest = Number(0,48,12), maxConsecutive = Number(1,7,5), timeLimit = Number(1,120,15);
    private readonly CheckBox twoDays = new() { Text = "Два поредни почивни дни", Checked = true, AutoSize = true };
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ink, Padding = new(12,0,0,0), AutoEllipsis = true };
    private readonly Label summary = new() { Dock = DockStyle.Top, Height = 124, Padding = new(12,10,12,10), ForeColor = Ink, BackColor = Pale, Text = "Генерирайте разписание, за да видите резултатите." };
    private readonly HoursChart chart = new() { Dock = DockStyle.Top, Height = 170 };
    private readonly Panel chartScroll = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
    private readonly List<Button> actions = [];
    private TabPage outputTab = null!, testTab = null!;
    private Scenario? lastInput;
    private SolveResult? lastResult;
    private List<BenchmarkRow> benchmarkRows = [];
    private bool busy;
    private bool loading;

    public MainForm()
    {
        Text = "ShiftOptimizer | Оптимизация на смени";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new(1250,850); MinimumSize = new(980,650);
        AutoScaleMode = AutoScaleMode.Font;
        Font = new("Segoe UI",10); BackColor = Color.White;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Color.White };
        root.ColumnStyles.Add(new(SizeType.Percent,100));
        root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.AutoSize)); root.RowStyles.Add(new(SizeType.Percent,100)); root.RowStyles.Add(new(SizeType.Absolute,Math.Max(38, Font.Height + 14)));
        Controls.Add(root);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Ink, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 2, Padding = new(18,8,12,10), Margin = new(0) };
        header.ColumnStyles.Add(new(SizeType.Percent,100));
        header.RowStyles.Add(new(SizeType.AutoSize)); header.RowStyles.Add(new(SizeType.AutoSize));
        header.Controls.Add(new Label { Text = "SHIFT OPTIMIZER", ForeColor = Color.White, Font = new("Segoe UI",22,FontStyle.Bold), AutoSize = true, Margin = new(0) },0,0);
        header.Controls.Add(new Label { Text = "Седмично планиране на персонал  /  Целочислено линейно програмиране", ForeColor = Color.FromArgb(192,216,229), AutoSize = true, Margin = new(2,2,0,0) },0,1);
        root.Controls.Add(header,0,0);
        var tools = Flow();
        tools.Controls.Add(new Label { Text = "Демо:", AutoSize = true, Margin = new(0,10,3,0) }); tools.Controls.Add(demoSize);
        AddButton(tools,"Зареди демо",() => LoadInput(DemoFactory.Create((int)demoSize.Value)));
        AddButton(tools,"Отвори JSON",OpenFile); AddButton(tools,"Запази JSON",SaveFile);
        AddButton(tools,"Експорт на график",ExportSchedule); AddButton(tools,"Тестове 5–50",async () => await RunBenchmark());
        root.Controls.Add(tools,0,1);
        var solveTools = Flow();
        solveTools.Controls.Add(new Label { Text = "Целева функция:", AutoSize = true, Margin = new(0,10,4,0) });
        foreach (var g in Enum.GetValues<ObjectiveKind>()) goal.Items.Add(Week.Goal(g)); goal.SelectedIndex = 0;
        solveTools.Controls.Add(goal);
        void FitGoal()
        {
            int widest = goal.Items.Cast<string>().Max(item => TextRenderer.MeasureText(item, goal.Font).Width);
            goal.Width = Math.Max(300, widest + 44);
            goal.DropDownWidth = goal.Width + 20;
        }
        goal.FontChanged += (_,_) => FitGoal();
        FitGoal();
        AddButton(solveTools,"Генерирай разписание",async () => await Optimize(),true);
        solveTools.Controls.Add(new Label { Text = "Лимит (s):", AutoSize = true, Margin = new(12,10,3,0) }); solveTools.Controls.Add(timeLimit);
        root.Controls.Add(solveTools,0,2);
        root.Controls.Add(tabs,0,3); root.Controls.Add(status,0,4);
        status.MinimumSize = new(0, Math.Max(30, Font.Height + 10));
        status.Margin = new(0,2,0,2);
        FitTextHeight(summary);
        SetupTabs();
        foreach (var g in new[] {employees, coverage, preferences})
        { g.CellValueChanged += (_,_) => MarkChanged(); g.RowsRemoved += (_,_) => MarkChanged(); g.UserAddedRow += (_,_) => MarkChanged(); }
        foreach (var n in new[] {maxHours,minRest,maxConsecutive,timeLimit}) n.ValueChanged += (_,_) => MarkChanged();
        twoDays.CheckedChanged += (_,_) => MarkChanged();
        goal.SelectedIndexChanged += (_,_) => MarkChanged();
        LoadInput(DemoFactory.Create(10));
    }
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(12,5,4,4), Margin = new(0), BackColor = Color.White };
    // Measure the actual text at the current font and width; recalculate on resize.
    private static void FitTextHeight(Label label)
    {
        void Fit()
        {
            if (label.Width <= label.Padding.Horizontal + 20) return;
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
            int width = label.Width - label.Padding.Horizontal - 8;
            int height = TextRenderer.MeasureText(label.Text, label.Font, new Size(width, 10000), flags).Height
                + label.Padding.Vertical + 8;
            if (label.Height != height) label.Height = height;
        }
        label.UseMnemonic = false;
        label.TextChanged += (_,_) => Fit();
        label.SizeChanged += (_,_) => Fit();
        label.FontChanged += (_,_) => Fit();
        label.PaddingChanged += (_,_) => Fit();
        label.HandleCreated += (_,_) => Fit();
        Fit();
    }
    private static NumericUpDown Number(int min,int max,int value) => new() { Minimum = min, Maximum = max, Value = value, Width = 67, Margin = new(3,5,8,2) };
    private void AddButton(FlowLayoutPanel panel,string text,Action action,bool primary = false)
    {
        var b = new Button { Text = text, AutoSize = true, MinimumSize = new(0,34), FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Pale, ForeColor = primary ? Color.White : Ink, Padding = new(7,0,7,0), Margin = new(3,1,3,1) };
        b.FlatAppearance.BorderColor = Color.FromArgb(205,219,226);
        b.Click += (_,_) => { try { action(); } catch(Exception ex) { ShowError(ex); } }; panel.Controls.Add(b); actions.Add(b);
    }
    private static DataGridView Grid(bool edit = true)
    {
        var g = new DataGridView { Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, AllowUserToAddRows = edit, AllowUserToDeleteRows = edit, ReadOnly = !edit, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.CellSelect, EnableHeadersVisualStyles = false, ColumnHeadersHeight = 38, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None };
        g.RowTemplate.Height = 30;
        g.ColumnHeadersDefaultCellStyle.BackColor = Ink; g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        g.ColumnHeadersDefaultCellStyle.Font = new("Segoe UI",9,FontStyle.Bold);
        g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        g.DefaultCellStyle.Padding = new(3,2,3,2);
        g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
        g.AlternatingRowsDefaultCellStyle.BackColor = Pale; g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(194,227,233); g.DefaultCellStyle.SelectionForeColor = Ink;
        g.DataError += (_,e) => { e.ThrowException = false; };
        return g;
    }
    private static void Columns(DataGridView grid,params string[] headers)
    {
        grid.Columns.Clear();
        for (int i = 0; i < headers.Length; i++) grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "c"+i, HeaderText = headers[i], SortMode = DataGridViewColumnSortMode.NotSortable, MinimumWidth = 45 });
    }
    private TabPage Tab(string name,Control content,string? hint = null)
    {
        var page = new TabPage(name) { Padding = new(9), BackColor = Color.White }; page.Controls.Add(content);
        if(hint is not null)
        {
            var hintLabel = new Label { Text = hint, Dock = DockStyle.Top, Height = 56, Padding = new(5,6,5,6), ForeColor = Ink };
            page.Controls.Add(hintLabel);
            FitTextHeight(hintLabel);
        }
        tabs.TabPages.Add(page); return page;
    }
    private void SetupTabs()
    {
        Columns(employees,"ID","Име","Умения (разделени със запетая)","Ставка €/ч","Макс. часове");
        employees.Columns[2].FillWeight = 220; employees.Columns[1].FillWeight = 150;
        employees.Columns[0].FillWeight = 65; employees.Columns[3].FillWeight = 75; employees.Columns[4].FillWeight = 85;
        employees.Columns[2].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        Tab("01  Служители",employees,"Редактирайте редовете директно. Добавяйте от празния ред; изтриване чрез маркиране на цял ред и Delete. ID трябва да е уникален.");
        employees.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        Columns(coverage,"Ден (1–7)","Смяна (1–3)","Общ брой","Необходимо умение","Мин. с умение");
        coverage.AllowUserToAddRows = false; coverage.AllowUserToDeleteRows = false;
        Tab("02  Покритие",coverage,"1 = Понеделник, 7 = Неделя. Смени: 1 = 06–14, 2 = 14–22, 3 = 22–06. Общият брой е точен; квалифицираните са част от него.");
        Columns(preferences,"ID служител","Ден (1–7)","Сутрешна","Следобедна","Нощна"); preferences.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        Tab("03  Предпочитания",preferences,"Оценка 0–5 (5 = най-желана); -1 = недостъпен. За почивен ден въведете -1 и в трите смени. Липсващ ред означава оценка 3 за всички смени.");
        var rulesPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(20), AutoScroll = true };
        void Rule(string text,Control ctl)
        {
            var line = new FlowLayoutPanel { Width = 790, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, MinimumSize = new(790,44) };
            line.Controls.Add(new Label { Text = text, AutoSize = true, MinimumSize = new(380,0), Margin = new(0,9,8,0) });
            line.Controls.Add(ctl); rulesPanel.Controls.Add(line);
        }
        Rule("Максимум работни часове на седмица",maxHours); Rule("Минимум почивка между смени (часове)",minRest); Rule("Максимум последователни работни дни",maxConsecutive); Rule("Седмична почивка в рамките на периода",twoDays);
        rulesPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new(790,0), Text = "Всяка смяна е 8 часа. Допуска се максимум една смяна на календарен ден на започване. Нощната смяна завършва на следващия ден. Ограниченията са за учебен модел и не включват предходната/следващата седмица или всички законови правила.", ForeColor = Ink });
        Tab("04  Ограничения",rulesPanel);
        Columns(roster,new[] {"Служител"}.Concat(Week.Days).Concat(new[] {"Часове","Разход €","Точки"}).ToArray());
        roster.Columns[0].FillWeight = 220; roster.Columns[0].MinimumWidth = 175;
        roster.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        for (int d = 1; d <= 7; d++)
        {
            roster.Columns[d].FillWeight = 65;
            roster.Columns[d].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }
        roster.Columns[8].MinimumWidth = 74; roster.Columns[9].MinimumWidth = 84; roster.Columns[10].MinimumWidth = 65;
        var output = new TabControl { Dock = DockStyle.Fill };
        var tablePage = new TabPage("Седмична таблица"); tablePage.Controls.Add(roster); output.TabPages.Add(tablePage);
        var graphPage = new TabPage("Графика на натоварването"); chartScroll.Controls.Add(chart); graphPage.Controls.Add(chartScroll); output.TabPages.Add(graphPage);
        Columns(detail,"Ден","Смяна","Изисквани","Назначени","Квалифицирани мин.","Квалифицирани реално","Служители"); detail.Columns[6].FillWeight = 290;
        detail.Columns[6].MinimumWidth = 170;
        detail.Columns[6].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        detail.Columns[4].MinimumWidth = 100; detail.Columns[5].MinimumWidth = 100;
        var coveragePage = new TabPage("Проверка на покритието"); coveragePage.Controls.Add(detail); output.TabPages.Add(coveragePage);
        var outPanel = new Panel { Dock = DockStyle.Fill }; outPanel.Controls.Add(output); outPanel.Controls.Add(summary);
        outputTab = Tab("05  Разписание",outPanel,"С = 06–14   |   Д = 14–22   |   Н = 22–06   |   — = почивка. Разписанието се проверява независимо от оптимизатора.");
        Columns(results,Benchmark.Headers); results.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
        testTab = Tab("06  Тестове",results,"Тестове с 5, 10, 25 и 50 служители, по три целеви функции. Времената са реално измерени на текущия компютър; CSV се предлага след изпълнение.");
    }
    private void MarkChanged()
    {
        if (loading || busy) return;
        if(lastResult is not null) status.Text = "Данните са променени. Показаният график е от последното изчисление; генерирайте нов.";
    }
    private void LoadInput(Scenario s)
    {
        s.Validate(); loading = true;
        try
        {
            employees.Rows.Clear(); coverage.Rows.Clear(); preferences.Rows.Clear();
            foreach(var e in s.Employees) employees.Rows.Add(e.Id,e.Name,e.Skills,e.HourlyRate,e.MaxHours);
            foreach(var c in s.Coverage.OrderBy(c=>c.Day).ThenBy(c=>c.Shift)) coverage.Rows.Add(c.Day+1,c.Shift+1,c.Count,c.Skill,c.SkilledCount);
            foreach(var p in s.Preferences) preferences.Rows.Add(p.EmployeeId,p.Day+1,p.Morning,p.Afternoon,p.Night);
            maxHours.Value=s.Rules.MaxWeeklyHours; minRest.Value=s.Rules.MinRestHours; maxConsecutive.Value=s.Rules.MaxConsecutiveDays; twoDays.Checked=s.Rules.RequireTwoDaysOff; timeLimit.Value=s.Rules.TimeLimitSeconds;
            ClearOutput(); tabs.SelectedIndex = 0; status.Text = $"Заредени {s.Employees.Count} служители. Изберете цел и генерирайте график.";
        } finally { loading = false; }
    }
    private static IEnumerable<DataGridViewRow> Rows(DataGridView g) => g.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow);
    private static string Cell(DataGridViewRow r,int c) => Convert.ToString(r.Cells[c].Value,CultureInfo.CurrentCulture)?.Trim() ?? "";
    private static int Int(DataGridViewRow r,int c) => int.TryParse(Cell(r,c),out int v) ? v : throw new ArgumentException($"Ред {r.Index+1}, колона {c+1}: очаква се цяло число.");
    private static decimal Money(DataGridViewRow r,int c)
    {
        string v=Cell(r,c).Replace(',','.');
        return decimal.TryParse(v,NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out decimal m) ? m : throw new ArgumentException($"Ред {r.Index+1}: невалидна ставка.");
    }
    private Scenario ReadInput()
    {
        employees.EndEdit(); coverage.EndEdit(); preferences.EndEdit();
        var s = new Scenario(Rows(employees).Select(r=>new Employee(Cell(r,0),Cell(r,1),Cell(r,2),Money(r,3),Int(r,4))).ToList(),
            Rows(coverage).Select(r=>new Coverage(Int(r,0)-1,Int(r,1)-1,Int(r,2),Cell(r,3),Int(r,4))).ToList(),
            Rows(preferences).Select(r=>new Preference(Cell(r,0),Int(r,1)-1,Int(r,2),Int(r,3),Int(r,4))).ToList(),
            new((int)maxHours.Value,(int)minRest.Value,(int)maxConsecutive.Value,twoDays.Checked,(int)timeLimit.Value));
        s.Validate(); return s;
    }
    private void OpenFile()
    {
        using var dialog = new OpenFileDialog { Filter="JSON (*.json)|*.json" };
        if(dialog.ShowDialog(this)==DialogResult.OK) LoadInput(ScenarioFile.Load(dialog.FileName));
    }
    private void SaveFile()
    {
        var s=ReadInput(); using var d=new SaveFileDialog { Filter="JSON (*.json)|*.json", FileName="scenario.json" };
        if(d.ShowDialog(this)==DialogResult.OK) { ScenarioFile.Save(d.FileName,s); status.Text="Сценарият е запазен."; }
    }
    private void ClearOutput()
    {
        lastInput=null; lastResult=null; roster.Rows.Clear(); detail.Rows.Clear(); chart.SetData([],40); summary.Text="Генерирайте разписание, за да видите резултатите.";
    }
    private void SetBusy(bool value)
    {
        busy=value; foreach(var b in actions) b.Enabled=!value;
        foreach(var c in new Control[] { employees,coverage,preferences,goal,demoSize,maxHours,minRest,maxConsecutive,twoDays,timeLimit }) c.Enabled=!value;
        UseWaitCursor=value;
    }
    private async Task Optimize()
    {
        if(busy) return;
        try
        {
            var s=ReadInput(); var g=(ObjectiveKind)goal.SelectedIndex; ClearOutput(); SetBusy(true); status.Text="Изграждане и решаване на ILP модела...";
            var r=await Task.Run(()=>new ScheduleOptimizer().Solve(s,g));
            lastInput=s; lastResult=r; Display(s,r,g); tabs.SelectedTab=outputTab; status.Text=r.Message;
        } catch(Exception ex) { ShowError(ex); } finally { SetBusy(false); }
    }
    private void Display(Scenario s,SolveResult r,ObjectiveKind g)
    {
        summary.Text=$"{Week.Goal(g)}  |  {r.Solver}  |  {r.State}  |  {r.Message}\r\nМодел: {r.VariableCount} променливи, {r.ConstraintCount} ограничения  •  Изграждане: {r.BuildMs:F2} ms  •  Решаване: {r.SolveMs:F2} ms  •  Общо: {r.TotalMs:F2} ms";
        if(!r.HasSchedule || r.Metrics is null) return;
        var m=r.Metrics;
        summary.Text += $"\r\nРазход: {m.Cost:F2} €  •  Общо: {m.TotalHours} ч.  •  Разлика: {m.Spread} ч.  •  Предпочитания: {m.PreferencePercent:F1}%  •  Покритие: {m.CoveragePercent:F0}%\r\nЦелева стойност: {r.Objective:F2}  |  Най-добра граница: {r.BestBound:F2}  |  Проверка на ограниченията: успешна";
        var pref=s.PreferenceMap(); var chartData=new List<(string Name,int Hours)>();
        foreach(var e in s.Employees)
        {
            var a=r.Assignments.Where(x=>x.EmployeeId==e.Id).ToList(); int hours=a.Count*Week.Hours;
            object[] cells=new object[11]; cells[0]=$"{e.Name} ({e.Id})";
            for(int d=0;d<7;d++) { var shift=a.FirstOrDefault(x=>x.Day==d); cells[d+1]=shift is null ? "—" : Week.Codes[shift.Shift]; }
            cells[8]=hours; cells[9]=(hours*e.HourlyRate).ToString("F2"); cells[10]=a.Sum(x=>pref.TryGetValue((e.Id,x.Day),out var p)?p.Score(x.Shift):3);
            int ri=roster.Rows.Add(cells);
            for(int d=1;d<=7;d++) roster.Rows[ri].Cells[d].Style.BackColor=cells[d].ToString() switch { "С"=>Color.FromArgb(208,238,222),"Д"=>Color.FromArgb(250,232,189),"Н"=>Color.FromArgb(218,225,249),_=>Color.FromArgb(240,242,244) };
            chartData.Add(($"{e.Name} ({e.Id})",hours));
        }
        var em=s.Employees.ToDictionary(e=>e.Id);
        foreach(var c in s.Coverage.OrderBy(c=>c.Day).ThenBy(c=>c.Shift))
        {
            var a=r.Assignments.Where(x=>x.Day==c.Day&&x.Shift==c.Shift).ToList();
            detail.Rows.Add(Week.Days[c.Day],Week.Shifts[c.Shift],c.Count,a.Count,c.SkilledCount,a.Count(x=>em[x.EmployeeId].HasSkill(c.Skill)),string.Join(", ",a.Select(x=>em[x.EmployeeId].Name)));
        }
        chart.SetData(chartData,s.Rules.MaxWeeklyHours);
    }
    private void ExportSchedule()
    {
        if(lastInput is null||lastResult is null||!lastResult.HasSchedule) { MessageBox.Show(this,"Първо генерирайте допустимо разписание."); return; }
        using var d=new SaveFileDialog { Filter="CSV (*.csv)|*.csv",FileName="schedule.csv" };
        if(d.ShowDialog(this)!=DialogResult.OK) return;
        static string Escape(object? x)=>"\""+(Convert.ToString(x,CultureInfo.InvariantCulture)??"").Replace("\"","\"\"")+"\"";
        using var w=new StreamWriter(d.FileName,false,new UTF8Encoding(true));
        w.WriteLine(string.Join(";",roster.Columns.Cast<DataGridViewColumn>().Select(c=>Escape(c.HeaderText))));
        foreach(var r in Rows(roster)) w.WriteLine(string.Join(";",r.Cells.Cast<DataGridViewCell>().Select(c=>Escape(c.Value))));
        status.Text="Експортиран е последният изчислен график.";
    }
    private async Task RunBenchmark()
    {
        if(busy) return;
        try
        {
            SetBusy(true); results.Rows.Clear(); benchmarkRows=[]; tabs.SelectedTab=testTab;
            int limit=(int)timeLimit.Value; int[] sizes=[5,10,25,50];
            foreach(int n in sizes)
            {
                foreach(var g in Enum.GetValues<ObjectiveKind>())
                {
                    status.Text=$"Тест: {n} служители | {Week.Goal(g)} ({benchmarkRows.Count+1}/12)";
                    var row=await Task.Run(()=> {var s=DemoFactory.Create(n); s=s with { Rules=s.Rules with {TimeLimitSeconds=limit} }; return new BenchmarkRow(n,g,new ScheduleOptimizer().Solve(s,g));});
                    benchmarkRows.Add(row); results.Rows.Add(Benchmark.Cells(row));
                }
            }
            status.Text="Завършени 12 теста. Проверете статусите и измерените времена.";
            using var d=new SaveFileDialog { Filter="CSV (*.csv)|*.csv", FileName="benchmark.csv" };
            if(d.ShowDialog(this)==DialogResult.OK) Benchmark.SaveCsv(d.FileName,benchmarkRows);
        } catch(Exception ex) { ShowError(ex); } finally { SetBusy(false); }
    }
    private void ShowError(Exception ex) { status.Text="Грешка: "+ex.Message; MessageBox.Show(this,ex.Message,"ShiftOptimizer",MessageBoxButtons.OK,MessageBoxIcon.Error); }
}

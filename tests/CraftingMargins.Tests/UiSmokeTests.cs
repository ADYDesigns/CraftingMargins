// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CraftingMargins.App;
using CraftingMargins.App.ViewModels;
using CraftingMargins.App.Views;
using CraftingMargins.Core;
using CraftingMargins.Data;

namespace CraftingMargins.Tests;

/// <summary>
/// Opens the real main window on the demo shop, with no display, and uses it the way a person
/// would: every tab is shown, things are edited, saved and reloaded.  These catch a screen
/// that no longer opens or a binding that broke, which the arithmetic tests can't.
///
/// Set CRAFTING_MARGINS_SCREENSHOTS to a folder to also save a picture of each tab, and
/// CRAFTING_MARGINS_SCREENSHOT_SIZE to a size such as 1600x900 (the Microsoft Store needs at least 1366x768).
/// </summary>
public sealed class UiSmokeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "CraftingMarginsTests", Guid.NewGuid().ToString("N"));
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    /// <summary>The real App (its styles and themes), drawn with Skia into memory.</summary>
    public static class TestAppBuilder
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<CraftingMargins.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>
    /// Runs an async test on the UI thread and waits for all of it.  Session.Dispatch(async () => …)
    /// on its own only waits for the test to reach its first await, so a failure after that was lost.
    /// </summary>
    private static Task Ui(Func<Task> test, CancellationToken ct) => Session.Dispatch(async () => { await test(); return true; }, ct);

    private (MainWindow Window, MainViewModel Vm) OpenDemo()
    {
        var real = new AppServices(new FolderAppPaths(_dir));
        var vm = new MainViewModel(AppServices.CreateDemo(real));
        var window = new MainWindow { DataContext = vm, Width = 1320, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("CRAFTING_MARGINS_SCREENSHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        if (frame is null) return;
        using var file = File.Create(Path.Combine(folder, name + ".png"));
#pragma warning disable CS0618   // the simple overload is all a test screenshot needs
        frame.Save(file);
#pragma warning restore CS0618
    }

    [Fact]
    public Task Every_tab_opens_on_the_demo_shop() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        if (Environment.GetEnvironmentVariable("CRAFTING_MARGINS_SCREENSHOT_SIZE")?.Split('x') is [var w, var h])
        {
            window.Width = int.Parse(w);
            window.Height = int.Parse(h);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.DoesNotContain("went wrong", vm.Status);
        Assert.DoesNotContain("Unsaved", vm.Status);           // nothing is "unsaved" on a fresh start
        Assert.Equal(vm.Services.Settings.ProfitFloor, vm.Settings.ProfitFloor);
        Assert.NotEmpty(vm.Settings.FeeVersions);
        Assert.NotEmpty(vm.Orders.Orders);
        Assert.NotEmpty(vm.Pricing.Rows);
        Assert.NotEmpty(vm.Products.Listings);

        string[] tabs = ["Home", "Monthly", "Orders", "Reports", "Pricing", "Products", "Expenses", "Taxes", "Settings", "About"];
        for (int tab = 0; tab < tabs.Length; tab++)
        {
            vm.SelectedTab = tab;
            Dispatcher.UIThread.RunJobs();
            Shot(window, $"{tab:00} {tabs[tab]}");
        }
        // Sub-tabs that hold the grids changed in this version.
        vm.SelectedTab = MainViewModel.TabOrders; vm.Orders.SelectedSubTab = 1; Dispatcher.UIThread.RunJobs(); Shot(window, "02b Sales outside Etsy");
        vm.SelectedTab = MainViewModel.TabReports; vm.Reports.SelectedSubTab = 2; Dispatcher.UIThread.RunJobs(); Shot(window, "03b Shipping");
        vm.SelectedTab = MainViewModel.TabProducts;
        for (int sub = 1; sub <= 3; sub++) { vm.Products.SelectedSubTab = sub; Dispatcher.UIThread.RunJobs(); Shot(window, $"05{(char)('a' + sub)} Products sub {sub}"); }
        vm.SelectedTab = MainViewModel.TabSettings;
        for (int sub = 1; sub <= 2; sub++) { vm.SettingsTab = sub; Dispatcher.UIThread.RunJobs(); Shot(window, $"08{(char)('a' + sub)} Settings sub {sub}"); }
        window.Close();
    }, CancellationToken.None);

    private static void Settle()
    {
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task The_materials_grid_shows_and_edits_material_names() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        vm.SelectedTab = MainViewModel.TabProducts; vm.Products.SelectedSubTab = 2;
        Settle();
        var grid = window.GetVisualDescendants().OfType<DataGrid>().Single(g => Avalonia.Automation.AutomationProperties.GetName(g) == "Materials");
        var shown = grid.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        foreach (var m in vm.Products.Materials.Take(3)) Assert.Contains(m.Name, shown);

        var row = vm.Products.Materials[0];
        grid.SelectedItem = row;
        grid.CurrentColumn = grid.Columns[0];
        Assert.True(grid.BeginEdit());
        Settle();
        grid.GetVisualDescendants().OfType<TextBox>().First(b => b.Text == row.Name).Text = "Renamed material";
        Assert.True(grid.CommitEdit());
        Assert.Equal("Renamed material", row.Name);
        window.Close();
    }, CancellationToken.None);

    [Theory]
    [InlineData(560)]
    [InlineData(640)]
    [InlineData(760)]
    [InlineData(860)]
    public Task A_part_with_many_materials_never_covers_the_buttons(double height) => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        window.Height = height;
        vm.SelectedTab = MainViewModel.TabProducts; vm.Products.SelectedSubTab = 1;
        Settle();
        vm.Products.SelectedPart = vm.Products.Parts[0];
        for (int n = 0; n < 8; n++) vm.Products.AddPartLineCommand.Execute(null);
        Settle();

        var grid = window.GetVisualDescendants().OfType<DataGrid>().Single(g => g.Name == "PartsGrid");
        double Top(Visual v) => v.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
        Button Find(string text) => window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == text);
        var save = Find("Save parts");
        Assert.True(Top(grid) >= Top(save) + save.Bounds.Height, $"At {height}: grid starts at {Top(grid)}, button ends at {Top(save) + save.Bounds.Height}");
        Shot(window, $"14 Part with many materials, {height}");
        var editor = window.GetVisualDescendants().OfType<DataGrid>().Single(g => Avalonia.Automation.AutomationProperties.GetName(g) == "Materials in this part");
        Assert.True(Top(editor) >= Top(grid) + grid.Bounds.Height, $"At {height}: the materials start at {Top(editor)}, the grid ends at {Top(grid) + grid.Bounds.Height}");
        // The buttons under the materials can be reached (scrolled to if the window is short).
        var add = Find("Add a material");
        add.BringIntoView();
        Settle();
        Assert.True(Top(add) + add.Bounds.Height <= height, $"At {height}: Add a material ends at {Top(add) + add.Bounds.Height}");
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_drop_down_list_keeps_one_width_while_it_scrolls() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        var box = new ComboBox { Width = 120, ItemsSource = Enumerable.Range(1, 80).Select(n => n == 70 ? "The one long name, far down the list, that everything must be as wide as" : $"Item {n}").ToList() };
        window.Content = box;
        Settle();
        box.IsDropDownOpen = true;
        Settle();
        var popup = box.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>().Single();
        var list = ((Visual)popup.Child!).GetVisualDescendants().OfType<ItemsPresenter>().Single();
        var atTop = popup.Child!.Bounds.Width;
        box.ScrollIntoView(69);
        Settle();
        Assert.Equal(atTop, popup.Child!.Bounds.Width, 1);
        Assert.True(atTop > 300, $"The list is only {atTop} wide, narrower than its longest item");
        Assert.NotNull(list);
        window.Close();
    }, CancellationToken.None);

    [Theory]
    [InlineData(900)]
    [InlineData(1100)]
    [InlineData(1320)]
    [InlineData(1800)]
    public Task The_tabs_and_the_attention_button_fit_on_one_row(double width) => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        window.Width = width;
        foreach (var tab in new[] { 0, 5, 9 })          // the selected tab is bold, so a little wider
        {
            vm.SelectedTab = tab;
            Settle();
            var tabs = window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "Tabs");
            var items = Enumerable.Range(0, tabs.ItemCount).Select(i => tabs.ContainerFromIndex(i)!).ToList();
            double X(Visual v) => v.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.X;
            double Y(Visual v) => v.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
            Assert.Single(items.Select(i => Math.Round(Y(i))).Distinct());
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AttentionButton");
            Assert.True(button.IsEffectivelyVisible);
            Assert.True(X(button) >= X(items[^1]) + items[^1].Bounds.Width, $"At {width}: the button starts at {X(button)}, the tabs end at {X(items[^1]) + items[^1].Bounds.Width}");
            Assert.True(X(button) + button.Bounds.Width <= width, $"At {width}: the button ends at {X(button) + button.Bounds.Width}");
            Assert.InRange(Y(items[0]), 0, 2);                                       // at the very top: no bar above
            if (width >= 1320) Assert.True(window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "AttentionFull").IsVisible);
        }
        Shot(window, $"15 Header {width}");
        window.Close();
    }, CancellationToken.None);

    /// <summary>These buttons act on the picked row.  With none picked, a click did nothing and said nothing.</summary>
    [Fact]
    public Task Home_buttons_say_when_nothing_is_selected() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        vm.SelectedTab = 0;
        Settle();
        vm.Attention.SelectedSuspect = null;
        vm.Attention.SelectedUnmapped = null;
        foreach (var command in new[] { vm.Attention.DropSuspectCommand, vm.Attention.KeepSuspectCommand, vm.Attention.GoToRulesCommand })
        {
            vm.Status = "";
            await command.ExecuteAsync(null);
            Assert.StartsWith("Nothing is selected.", vm.Status);
        }
        Assert.Contains("Name on keychain", vm.Attention.SuspectNames);      // and nothing was changed
        Assert.Equal(0, vm.SelectedTab);

        // Once the text is gone from the sales, so is the warning.
        Assert.True(vm.Services.Db.StripVariationName("Name on keychain") > 0);
        await vm.RefreshAsync("");
        Assert.False(vm.Attention.HasSuspects);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_cancelled_order_shows_what_it_cost_and_takes_an_answer_about_the_item() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var db = vm.Services.Db;
        // A demo order with a label of its own is cancelled: every line of it on the statement is given back.
        var before = vm.Orders.Orders.First(o => o is { OnStatement: true, Label: < 0, LabelShared: false, IsOther: false, IsVoided: false, Refunds: 0, Costs: < 0 });
        var order = db.LoadOrders().Single(o => o.OrderId == before.OrderId);
        order.Status = "Canceled";
        db.UpsertOrders([order]);
        var month = before.SaleDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var lines = db.LoadStatement().Where(l => l.Month == month).ToList();
        var back = lines.Where(l => l.OrderId == order.OrderId).Select(l => new StatementLine
        {
            Date = l.Date, Type = l.Type == "Sale" ? "Refund" : l.Type, Title = l.Type == "Sale" ? $"Refund for Order #{order.OrderId}" : "Credit for " + l.Title,
            Info = l.Info, Amount = -l.Amount, FeesAndTaxes = -l.FeesAndTaxes, Net = -l.Net, OrderId = l.OrderId, SourceFile = l.SourceFile,
        }).ToList();
        db.ReplaceStatementMonths([month], [.. lines, .. back]);
        await vm.RefreshAsync();

        vm.SelectedTab = MainViewModel.TabOrders;
        vm.Orders.Selected = vm.Orders.Orders.First(o => !o.IsVoided);
        Settle();
        ComboBox Choice() => window.GetVisualDescendants().OfType<ComboBox>().Single(c => Avalonia.Automation.AutomationProperties.GetName(c) == "What happened to the item");
        Assert.False(Choice().IsEffectivelyVisible);                       // an ordinary order isn't asked about

        vm.Orders.Filter = "Cancelled";
        vm.Orders.Selected = Assert.Single(vm.Orders.Orders);
        Settle();
        var shown = vm.Orders.Selected!;
        Assert.True(Choice().IsEffectivelyVisible);
        Assert.Equal("Work it out from the label", Choice().SelectedItem);
        Assert.Equal((before.Label + before.Costs + before.Packaging, before.Label, before.Costs), (shown.Profit, shown.Label, shown.Costs));
        Assert.Contains("0 orders · 1 cancelled or refunded, which cost", vm.Orders.Summary);
        Shot(window, "02c Cancelled order");

        Choice().SelectedItem = "I have the item";
        await vm.Orders.SaveItemChoiceCommand.ExecuteAsync(null);
        Settle();
        Assert.Equal((0m, Order.ItemKept), (vm.Orders.Selected!.Costs, vm.Orders.Selected.ItemOutcome));
        Assert.Equal("I have the item", Choice().SelectedItem);            // and it's still chosen after the reload
        window.Close();
    }, CancellationToken.None);

    /// <summary>A table that only shows numbers must not write its rounded text back over the exact ones.</summary>
    [Fact]
    public Task Showing_a_table_never_changes_the_numbers_in_it() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        var r = vm.Reports;
        (string Name, System.Collections.IEnumerable Rows)[] tables =
        [
            ("Orders", vm.Orders.Orders), ("Monthly P&L", vm.Pnl.Rows), ("Products", r.Products), ("Ads", r.AdRows), ("Shipping", r.ShippingRows),
            ("Lost on shipping", r.LostOnShipping), ("Discounts", r.Discounted), ("Years", r.YearRows), ("Pricing", vm.Pricing.Rows),
        ];
        static List<string> Numbers(System.Collections.IEnumerable rows) => [.. rows.Cast<object>().Select(row => string.Join(" ", row.GetType().GetProperties()
            .Where(p => p.PropertyType == typeof(decimal) || p.PropertyType == typeof(decimal?)).Select(p => $"{p.Name}={p.GetValue(row)}")))];
        var before = tables.Select(t => Numbers(t.Rows)).ToList();
        for (int tab = MainViewModel.TabHome; tab <= MainViewModel.TabProducts; tab++)
        {
            vm.SelectedTab = tab;
            Settle();
            if (tab == MainViewModel.TabReports)
                for (int sub = 0; sub < 5; sub++) { vm.Reports.SelectedSubTab = sub; Settle(); }
        }
        var changed = tables.Select((t, i) => (t.Name, Bad: Numbers(t.Rows).Zip(before[i]).FirstOrDefault(x => x.First != x.Second))).Where(x => x.Bad.First is not null)
            .Select(x => $"{x.Name}: was {x.Bad.Second}, now {x.Bad.First}").ToList();
        Assert.True(changed.Count == 0, string.Join("\n", changed));
        window.Close();
    }, CancellationToken.None);
    [Fact]
    public Task Every_table_has_its_cells_under_their_headings() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        var checkedGrids = 0;
        void CheckShowing(string where)
        {
            Settle();
            foreach (var grid in window.GetVisualDescendants().OfType<DataGrid>().Where(g => g.IsEffectivelyVisible))
            {
                var name = $"{where}, {Avalonia.Automation.AutomationProperties.GetName(grid)}";
                double X(Visual v) => v.TranslatePoint(new Avalonia.Point(0, 0), grid)!.Value.X;
                double Right(Visual v) => X(v) + v.Bounds.Width;
                var headings = grid.GetVisualDescendants().OfType<DataGridColumnHeader>().Where(h => h.IsVisible && h.Bounds.Width > 0).OrderBy(X).ToList();
                if (grid.GetVisualDescendants().OfType<DataGridRowGroupHeader>().Any()) continue;   // grouped (Taxes): an indent before the first column
                if (grid.GetVisualDescendants().OfType<DataGridRow>().FirstOrDefault(r => r.IsVisible) is not { } row) continue;
                var columns = grid.Columns.Where(c => c.IsVisible).OrderBy(c => c.DisplayIndex).ToList();
                var cells = row.GetVisualDescendants().OfType<DataGridCell>().Where(c => c.IsVisible && c.Bounds.Width > 0).OrderBy(X).ToList();
                // (a table narrower than its space ends with an empty filler, in the headings and the rows)
                Assert.True(headings.Count == cells.Count && cells.Count - columns.Count is 0 or 1, $"{name}: {headings.Count} headings, {cells.Count} cells, {columns.Count} columns");
                for (int i = 0; i < columns.Count; i++)
                {
                    Assert.True(Math.Abs(X(headings[i]) - X(cells[i])) < 0.5 && Math.Abs(headings[i].Bounds.Width - cells[i].Bounds.Width) < 0.5,
                        $"{name}, '{headings[i].Content}': heading {X(headings[i])}+{headings[i].Bounds.Width}, cell {X(cells[i])}+{cells[i].Bounds.Width}");
                    // A column isn't squeezed narrower than it was given to make room for others.
                    if (columns[i].Width.IsAbsolute)
                        Assert.True(cells[i].Bounds.Width >= columns[i].Width.Value - 0.5, $"{name}, '{headings[i].Content}': {cells[i].Bounds.Width} wide, given {columns[i].Width.Value}");
                    // Over numbers, the heading ends where the numbers end.
                    if (!cells[i].Classes.Contains("num") ) continue;
                    var words = headings[i].GetVisualDescendants().OfType<TextBlock>().First();
                    var value = cells[i].GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text));
                    if (value is not null)
                        Assert.True(Math.Abs(Right(words) - Right(value)) <= 2, $"{name}, '{headings[i].Content}': heading ends at {Right(words)}, the number at {Right(value)}");
                }
                checkedGrids++;
            }
        }
        for (int tab = 0; tab < 10; tab++) { vm.SelectedTab = tab; CheckShowing($"Tab {tab}"); }
        vm.SelectedTab = MainViewModel.TabOrders; vm.Orders.SelectedSubTab = 1; CheckShowing("Sales outside Etsy");
        vm.SelectedTab = MainViewModel.TabReports;
        for (int sub = 1; sub <= 3; sub++) { vm.Reports.SelectedSubTab = sub; CheckShowing($"Reports {sub}"); }
        vm.SelectedTab = MainViewModel.TabProducts;
        for (int sub = 1; sub <= 3; sub++) { vm.Products.SelectedSubTab = sub; CheckShowing($"Products {sub}"); }
        Assert.True(checkedGrids >= 6, $"Only {checkedGrids} tables were checked");

        // The Ad column has a heading, so it can be sorted.
        vm.SelectedTab = MainViewModel.TabOrders; vm.Orders.SelectedSubTab = 0; Settle();
        var orders = window.GetVisualDescendants().OfType<DataGrid>().Single(g => Avalonia.Automation.AutomationProperties.GetName(g) == "Orders");
        var ad = orders.Columns.Single(c => c.Header as string == "Ad");
        Assert.Equal("AdAttributed", ad.SortMemberPath);
        Shot(window, "16 Orders headings");
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_table_wider_than_its_space_scrolls_to_its_last_column() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        vm.SelectedTab = MainViewModel.TabPricing;
        Settle();
        var grid = window.GetVisualDescendants().OfType<DataGrid>().Single(g => g.Name == "PricingGrid");
        double Left(Visual v) => v.TranslatePoint(new Avalonia.Point(0, 0), grid)!.Value.X;
        var bar = grid.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().Single(b => b.Name == "PART_VerticalScrollbar");
        Assert.True(bar.IsVisible);

        // Headings are cut off where the numbers are, not drawn over the scroll bar's space.
        var headings = grid.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "PART_ColumnHeadersPresenter");
        Assert.True(headings.ClipToBounds, "The headings run on past the rows");
        Assert.True(Left(headings) + headings.Bounds.Width <= Left(bar) + 0.5);

        // Scrolled all the way, the last column is clear of the scroll bar.
        var last = grid.Columns.Where(c => c.IsVisible).OrderBy(c => c.DisplayIndex).Last();
        // (twice: the columns at the end only get their full width once they've been on screen)
        for (int i = 0; i < 2; i++) { grid.ScrollIntoView(vm.Pricing.Rows[0], last); Settle(); }
        var cell = grid.GetVisualDescendants().OfType<DataGridCell>().First(c => DataGridColumn.GetColumnContainingElement(c) == last && c.IsVisible);
        Assert.True(Left(cell) + cell.Bounds.Width <= Left(bar) + 0.5, $"The last column ends at {Left(cell) + cell.Bounds.Width}, the scroll bar starts at {Left(bar)}");
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_attention_button_opens_home_from_any_tab_and_home_can_choose_files() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        vm.SelectedTab = MainViewModel.TabTaxes;
        Settle();
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AttentionButton");
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle();
        Assert.Equal(MainViewModel.TabHome, vm.SelectedTab);
        var attention = window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "AttentionSection");
        var y = attention.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
        Assert.InRange(y, 0, window.Height);                                         // scrolled to

        // With data the drop zone still offers a file picker; in the demo, where nothing can be imported, it doesn't.
        Button Link() => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BrowseMoreButton");
        Assert.True(vm.Home.HasData);
        Assert.False(Link().IsEffectivelyVisible);
        vm.Home.CanImport = true;
        Settle();
        Assert.True(Link().IsEffectivelyVisible);
        window.Close();
    }, CancellationToken.None);

    [Theory]
    [InlineData(ThemeMode.Light, AccentColor.Blue)]
    [InlineData(ThemeMode.Light, AccentColor.Teal)]
    [InlineData(ThemeMode.Dark, AccentColor.Blue)]
    [InlineData(ThemeMode.Dark, AccentColor.Teal)]
    public Task Main_tabs_are_readable_in_every_theme(ThemeMode mode, AccentColor accent) => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        try
        {
            AppTheme.Apply(Application.Current!, mode, accent);
            vm.SelectedTab = MainViewModel.TabProducts;
            Settle();
            var tabs = window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "Tabs");
            for (int i = 0; i < tabs.ItemCount; i++)
            {
                var text = tabs.ContainerFromIndex(i)!.GetVisualDescendants().OfType<TextBlock>().First();
                Assert.Equal(Avalonia.Media.Colors.White, (text.Foreground as Avalonia.Media.ISolidColorBrush)?.Color);
            }
            // The tabs inside a page keep their own colours (white on white would vanish).
            var sub = window.GetVisualDescendants().OfType<TabControl>().First(t => t.Classes.Contains("sub"));
            if (mode == ThemeMode.Light)
                for (int i = 0; i < sub.ItemCount; i++)
                    Assert.NotEqual(Avalonia.Media.Colors.White, (sub.ContainerFromIndex(i)!.GetVisualDescendants().OfType<TextBlock>().First().Foreground as Avalonia.Media.ISolidColorBrush)?.Color);
            Shot(window, $"16 Header {mode} {accent}");
        }
        finally { AppTheme.Apply(Application.Current!, ThemeMode.System, AccentColor.Blue); window.Close(); }
    }, CancellationToken.None);

    private const string ListingsCsv = "TITLE,DESCRIPTION,PRICE,CURRENCY_CODE,QUANTITY,TAGS,MATERIALS,VARIATION 1 TYPE,VARIATION 1 NAME,VARIATION 1 VALUES\nPen cup,,9.99,USD,5,,,,,\n";

    private (MainViewModel Vm, string File) OpenEmptyShop()
    {
        var vm = new MainViewModel(new AppServices(new FolderAppPaths(Path.Combine(_dir, "shop"))));
        var file = Path.Combine(_dir, "EtsyListingsDownload.csv");
        File.WriteAllText(file, ListingsCsv);
        Assert.Equal(CsvKind.Listings, CsvImporter.PeekKind(file));
        return (vm, file);
    }

    [Fact]
    public Task An_ordinary_copy_is_not_taken_for_the_store_copy() => Ui(() =>
    {
        var (vm, _) = OpenEmptyShop();
        Assert.False(StorePackage.IsPackaged);
        Assert.True(vm.Settings.ShowUpdateCheck);                           // only the Store copy hides it
        Assert.Contains("check of GitHub", TermsWindow.PrivacyStatement);
        return Task.CompletedTask;
    }, CancellationToken.None);

    [Fact]
    public Task A_material_in_an_earlier_recipe_of_a_part_cannot_be_deleted() => Ui(async () =>
    {
        var (vm, _) = OpenEmptyShop();
        var db = vm.Services.Db;
        db.SaveMaterials([new Material { Name = "Old resin", Prices = [new(new DateOnly(2026, 1, 1), 1m)] }, new Material { Name = "New resin", Prices = [new(new DateOnly(2026, 1, 1), 1m)] }]);
        long Id(string name) => db.LoadMaterials().Single(m => m.Name == name).Id;
        db.SaveParts([new Part { Name = "Lamp", Versions = [new(new DateOnly(2026, 1, 1), [new(Id("Old resin"), 5)], 0, 0), new(new DateOnly(2026, 6, 1), [new(Id("New resin"), 5)], 0, 0)] }]);
        await vm.RefreshAsync("");

        vm.Products.SelectedMaterial = vm.Products.Materials.Single(m => m.Name == "Old resin");
        vm.Products.DeleteMaterialCommand.Execute(null);

        Assert.Equal(2, vm.Products.Materials.Count);
        Assert.Contains("Lamp", vm.Status);
    }, CancellationToken.None);
    [Fact]
    public Task A_dropped_listings_file_says_listings_come_from_the_sync_while_connected() => Ui(async () =>
    {
        var (vm, file) = OpenEmptyShop();
        var costs = Path.Combine(_dir, "Crafting Margins materials.csv");
        File.WriteAllText(costs, "Material,Unit,Cost per unit,Price from\nPLA,g,0.018,2026-01-01\n");
        vm.EtsyConnected = () => true;

        await vm.ImportFiles([file, costs]);
        Assert.Empty(vm.Services.Db.LoadListings());                        // the listings file isn't stored
        Assert.Single(vm.Services.Db.LoadMaterials());                      // the other file still is
        Assert.Equal(2, vm.Home.ImportResults.Count);
        var line = Assert.Single(vm.Home.ImportResults, r => !r.Ok);
        Assert.Equal(("EtsyListingsDownload.csv", MainViewModel.ListingsComeFromSync), (line.FileName, line.Summary));
        Assert.Null(vm.Services.Settings.LastApiSync);                      // told, not synced

        await vm.ImportFiles([file]);                                       // on its own: the status line says so too
        Assert.StartsWith(MainViewModel.ListingsComeFromSync, vm.Status);
    }, CancellationToken.None);

    [Fact]
    public Task A_listings_file_is_imported_when_etsy_is_not_connected() => Ui(async () =>
    {
        var (vm, file) = OpenEmptyShop();
        vm.EtsyConnected = () => false;
        await vm.ImportFiles([file]);
        Assert.Equal("Pen cup", Assert.Single(vm.Services.Db.LoadListings()).Title);
        Assert.True(Assert.Single(vm.Home.ImportResults).Ok);
    }, CancellationToken.None);

    [Fact]
    public Task The_profit_goal_can_be_ignored_for_an_option_and_checked_again() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        vm.SelectedTab = MainViewModel.TabPricing;
        Settle();
        var p = vm.Pricing;
        int before = p.BelowFloorCount;
        Assert.False(p.HasIgnored);

        p.Selected = p.AllRows.First(r => r.Cost is null);
        Assert.False(p.ToggleIgnoreGoalCommand.CanExecute(null));            // no cost is a different problem
        p.Selected = p.AllRows.First(r => r.Ok);
        Assert.False(p.ToggleIgnoreGoalCommand.CanExecute(null));            // nothing to ignore
        var row = p.AllRows.First(r => r.BelowFloor);
        p.Selected = row;
        Assert.False(p.SelectedIgnoresGoal);
        await p.ToggleIgnoreGoalCommand.ExecuteAsync(null);
        Settle();
        Assert.Equal((before - 1, 1), (p.BelowFloorCount, p.IgnoredCount));
        Assert.Contains("Profit goal ignored", vm.Status);
        Assert.Equal("Ignored (1)", p.IgnoredText);

        p.OnlyProblems = true;
        Assert.DoesNotContain(p.Rows, r => r.GoalIgnored);
        p.OnlyProblems = false; p.OnlyIgnored = true;
        var ignored = Assert.Single(p.Rows);
        Assert.Equal((row.ListingId, row.Options), (ignored.ListingId, ignored.Options));
        Shot(window, "17 Pricing, ignored");
        p.OnlyIgnored = false; Settle();
        Shot(window, "17 Pricing, one ignored among all");

        p.Selected = p.AllRows.Single(r => r.GoalIgnored);
        Assert.True(p.SelectedIgnoresGoal);
        await p.ToggleIgnoreGoalCommand.ExecuteAsync(null);
        Assert.Equal((before, 0, false), (p.BelowFloorCount, p.IgnoredCount, p.HasIgnored));
        Assert.Empty(vm.Services.Db.LoadIgnoredGoals());

        // Everything below the goal ignored: Home says so instead of a bare "None".
        while (p.AllRows.FirstOrDefault(r => r.BelowFloor) is { } next) { p.Selected = next; await p.ToggleIgnoreGoalCommand.ExecuteAsync(null); }
        Assert.Equal($"None ({before} ignored)", vm.Home.BelowFloor);
        Assert.True(vm.Home.BelowFloorOk);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_window_opens_the_way_it_was_closed() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        window.Width = 1100; window.Height = 700;
        Dispatcher.UIThread.RunJobs();
        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        window.Close();
        Dispatcher.UIThread.RunJobs();

        var saved = vm.Services.Settings.Window;
        Assert.NotNull(saved);
        Assert.True(saved.Maximized);
        Assert.Equal((1100d, 700d), (saved.Width, saved.Height));                  // the size to go back to when un-maximized

        var again = new MainWindow { DataContext = vm };
        Assert.Equal(WindowState.Maximized, again.WindowState);
        Assert.Equal((1100d, 700d), (again.Width, again.Height));

        // Closed un-maximized: it opens that way too.
        again.Show(); Dispatcher.UIThread.RunJobs();
        again.WindowState = WindowState.Normal; Dispatcher.UIThread.RunJobs();
        again.Close(); Dispatcher.UIThread.RunJobs();
        Assert.False(vm.Services.Settings.Window!.Maximized);
        Assert.Equal(WindowState.Normal, new MainWindow { DataContext = vm }.WindowState);
    }, CancellationToken.None);

    [Fact]
    public Task A_part_can_be_made_from_an_uncosted_option_on_the_pricing_check() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        // Leave the Parts grid scrolled to the bottom, so the new part has to be scrolled to.
        vm.SelectedTab = MainViewModel.TabProducts; vm.Products.SelectedSubTab = 1;
        Dispatcher.UIThread.RunJobs();
        vm.Products.SelectedPart = vm.Products.Parts[^1];
        Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
        vm.SelectedTab = MainViewModel.TabPricing;
        Dispatcher.UIThread.RunJobs();

        // A costed option (below the goal or not) already has its parts: the menu item is greyed out.
        vm.Pricing.Selected = vm.Pricing.Rows.First(r => r.Cost is not null);
        Assert.False(vm.Pricing.CreatePartForOptionCommand.CanExecute(null));
        Assert.Contains("already has a cost", vm.Pricing.CreatePartHeader);

        var row = vm.Pricing.Rows.First(r => r.HasNoRule);
        vm.Pricing.Selected = row;
        Assert.True(vm.Pricing.CreatePartForOptionCommand.CanExecute(null));
        await vm.Pricing.CreatePartForOptionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((MainViewModel.TabProducts, 1), (vm.SelectedTab, vm.Products.SelectedSubTab));   // Products & Costs → Parts
        var part = vm.Products.SelectedPart;
        Assert.NotNull(part);
        Assert.StartsWith(CraftingMargins.Core.Suggestions.Short(row.Title), part.Name);
        Assert.False(part.Ok);                                                                         // nothing in it yet: flagged
        // Scrolled to: its row is on screen inside the Parts grid.
        Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
        var grid = window.GetVisualDescendants().OfType<DataGrid>().Single(g => g.Name == "PartsGrid");
        var shown = grid.GetVisualDescendants().OfType<DataGridRow>().SingleOrDefault(r => ReferenceEquals(r.DataContext, part) && r.IsVisible);
        Assert.NotNull(shown);
        var top = shown.TranslatePoint(new Avalonia.Point(0, 0), grid)!.Value.Y;
        Assert.InRange(top, 0, grid.Bounds.Height - shown.Bounds.Height);
        Assert.Contains(vm.Services.Db.LoadRules(), r => r.ListingId == row.ListingId && r.Parts.Any(p => p.PartId == part.Model.Id));
        // Now it has a rule, but an empty part: still no cost on Pricing (never a green dot for $0), and no second part offered.
        var after = vm.Pricing.AllRows.First(r => r.ListingId == row.ListingId && r.Options == row.Options);
        Assert.Equal((false, (decimal?)null), (after.HasNoRule, after.Cost));
        Assert.Contains("$0 so far", after.Problem);
        Assert.Contains("Made the part", vm.Status);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_app_follows_a_region_that_writes_numbers_differently() => Ui(async () =>
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            var (window, vm) = OpenDemo();
            Assert.DoesNotContain("went wrong", vm.Status);
            Assert.Contains(",", vm.Home.YearProfit);                             // "$1.234,56": decimal comma on screen

            // What is typed is read the same way it is shown...
            Assert.True(Input.TryMoney("1.234,56", out var typed));
            Assert.Equal(1234.56m, typed);
            vm.SelectedTab = MainViewModel.TabOrders;
            vm.Orders.Selected = vm.Orders.Orders[0];
            vm.Orders.ExtraShipping = "4,50";
            await vm.Orders.SaveExtraShippingCommand.ExecuteAsync(null);
            // ...and what is stored doesn't depend on the region.
            Assert.Equal(4.50m, vm.Services.Db.LoadOrders().Single(o => o.OrderId == vm.Orders.Selected!.OrderId).ExtraShippingCost);
            Dispatcher.UIThread.RunJobs();
            Shot(window, "11 German region, Orders");
            vm.SelectedTab = MainViewModel.TabExpenses;
            Dispatcher.UIThread.RunJobs();
            Shot(window, "11b German region, Expenses");
            window.Close();
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }, CancellationToken.None);

    /// <summary>Every box, list and table on screen, with the name a screen reader would say for it.</summary>
    private static List<string> Unnamed(Window window, string where)
    {
        Dispatcher.UIThread.RunJobs();
        return [.. window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible && Accessibility.NeedsName(c))
            .Where(c => c.TemplatedParent is null or DataGridCell or ContentPresenter)      // not the inner parts of another control
            .Where(c => string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(c)))
            .Select(c => $"{where}: {c.GetType().Name} {(c as TextBox)?.Text ?? c.Name}")];
    }

    [Fact]
    public Task Every_input_on_every_tab_has_a_name_a_screen_reader_can_say() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        var missing = new List<string>();
        var said = new List<string>();
        void Check(string where)
        {
            missing.AddRange(Unnamed(window, where));
            // With CRAFTING_MARGINS_SCREENSHOTS set, also write down every name, to read them over.
            said.AddRange(window.GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && Accessibility.NeedsName(c) && c.TemplatedParent is null or DataGridCell or ContentPresenter)
                .Select(c => $"{where,-22} {c.GetType().Name,-18} {Avalonia.Automation.AutomationProperties.GetName(c)}"));
        }

        for (int tab = 0; tab <= MainViewModel.TabAbout; tab++) { vm.SelectedTab = tab; Check($"tab {tab}"); }
        vm.SelectedTab = MainViewModel.TabOrders;
        vm.Orders.Selected = vm.Orders.Orders[0]; Check("orders, one picked");
        vm.Orders.SelectedSubTab = 1; Check("sales outside Etsy");
        vm.SelectedTab = MainViewModel.TabReports;
        for (int sub = 0; sub <= 4; sub++) { vm.Reports.SelectedSubTab = sub; Check($"reports {sub}"); }
        vm.SelectedTab = MainViewModel.TabPricing;
        for (int sub = 0; sub <= 2; sub++) { vm.Pricing.SelectedSubTab = sub; Check($"pricing {sub}"); }
        vm.SelectedTab = MainViewModel.TabProducts;
        for (int sub = 0; sub <= 3; sub++) { vm.Products.SelectedSubTab = sub; Check($"products {sub}"); }
        vm.SelectedTab = MainViewModel.TabSettings;
        for (int sub = 0; sub <= 2; sub++) { vm.SettingsTab = sub; Check($"settings {sub}"); }
        window.Close();

        var terms = new TermsWindow(new AppServices(new FolderAppPaths(Path.Combine(_dir, "terms"))));
        terms.Show();
        missing.AddRange(Unnamed(terms, "welcome"));
        terms.Close();

        if (Environment.GetEnvironmentVariable("CRAFTING_MARGINS_SCREENSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "Screen reader names.txt"), said.Distinct());
        }
        Assert.True(missing.Count == 0, "No name for a screen reader:\n" + string.Join("\n", missing.Distinct()));
    }, CancellationToken.None);

    [Fact]
    public Task Renaming_an_item_sold_outside_etsy_takes_its_cost_rules_along() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var db = vm.Services.Db;
        vm.Orders.AddOtherSaleCommand.Execute(null);
        var row = vm.Orders.SelectedOtherSale!;
        row.Item = "Hand painted widgit";                       // a typo, to be fixed later
        row.Price = 12m;
        await vm.Orders.SaveOtherSalesCommand.ExecuteAsync(null);
        var oldId = CraftingMargins.Core.OtherItem.IdFor("Hand painted widgit");
        var rules = db.LoadRules();
        rules.Add(new CraftingMargins.Core.MappingRule { ListingId = oldId, Name = "Widget", FixedCost = 3m });
        db.SaveRules(rules);
        await vm.RefreshAsync();

        vm.Orders.OtherSales.Single(r => r.Item == "Hand painted widgit").Item = "Hand painted widget";
        await vm.Orders.SaveOtherSalesCommand.ExecuteAsync(null);

        var newId = CraftingMargins.Core.OtherItem.IdFor("Hand painted widget");
        Assert.Contains(db.LoadRules(), r => r.ListingId == newId && r.Name == "Widget");
        Assert.DoesNotContain(db.LoadRules(), r => r.ListingId == oldId);
        Assert.Contains("moved to the new name", vm.Status);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_same_retired_option_cannot_be_saved_twice() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var p = vm.Products;
        var before = vm.Services.Db.LoadAliases().Count;
        foreach (var newValue in new[] { "Charcoal", "Slate" })
        {
            p.AddAliasCommand.Execute(null);
            var a = p.SelectedAlias!;
            a.ListingId = "";
            a.VariationName = "Color";
            a.OldValue = newValue == "Charcoal" ? "Grey" : "grey ";     // the same old value, typed a little differently
            a.NewValue = newValue;
        }
        await p.SaveAliasesCommand.ExecuteAsync(null);
        Assert.Contains("listed twice", vm.Status);
        Assert.Equal(before, vm.Services.Db.LoadAliases().Count);       // nothing saved
        Assert.True(p.AliasesEdit.IsDirty);

        p.DeleteAliasCommand.Execute(null);                             // remove the second one
        await p.SaveAliasesCommand.ExecuteAsync(null);
        Assert.Equal(before + 1, vm.Services.Db.LoadAliases().Count);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_table_focus_outline_is_a_setting_that_takes_effect_at_once_and_is_remembered() => Session.Dispatch(() =>
    {
        var (window, vm) = OpenDemo();
        try
        {
            Assert.True(new AppSettings().ShowTableFocusOutline);                 // on for a new user
            Assert.True(vm.Settings.ShowTableFocusOutline);
            vm.Settings.ShowTableFocusOutline = false;                             // untick it in Settings → Appearance
            vm.SelectedTab = MainViewModel.TabOrders;
            Dispatcher.UIThread.RunJobs();
            var grid = window.GetVisualDescendants().OfType<DataGrid>()
                .First(g => g.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(g) == "Orders");
            grid.Focus();
            grid.SelectedIndex = 3;
            grid.CurrentColumn = grid.Columns[1];
            Dispatcher.UIThread.RunJobs();

            bool OutlineShowing()
            {
                Dispatcher.UIThread.RunJobs();
                return grid.GetVisualDescendants().OfType<DataGridCell>()
                    .SelectMany(c => c.GetVisualDescendants().OfType<Grid>().Where(g => g.Name == "FocusVisual"))
                    .Any(g => g.IsEffectivelyVisible);
            }

            Assert.False(OutlineShowing());
            Shot(window, "12 Focus outline setting off");

            vm.Settings.ShowTableFocusOutline = true;                              // the tick box in Settings → Appearance
            Assert.True(OutlineShowing());                                         // the same window, no restart
            Assert.True(vm.Services.Settings.ShowTableFocusOutline);
            Assert.True(AppSettings.Load(vm.Services.Paths).ShowTableFocusOutline);    // saved straight away
            Shot(window, "13 Focus outline setting on");

            vm.Settings.ShowTableFocusOutline = false;
            Assert.False(OutlineShowing());
        }
        finally
        {
            AppTheme.ShowTableFocusOutline(Application.Current!, false);          // the app is shared by the other tests
            window.Close();
        }
    }, CancellationToken.None);


    [Fact]
    public Task The_welcome_screen_opens() => Session.Dispatch(() =>
    {
        var terms = new TermsWindow(new AppServices(new FolderAppPaths(_dir)));
        terms.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Crafting Margins", TermsWindow.PrivacyStatement);
        Assert.Contains(Path.Combine("Documents", "Crafting Margins"), TermsWindow.PrivacyStatement);
        Shot(terms, "10 Welcome");
        terms.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Unsaved_edits_survive_a_reload_and_another_grids_save() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var p = vm.Products;
        Assert.Empty(vm.UnsavedNames());
        Assert.DoesNotContain("Unsaved", vm.Status);

        // Edit a part and a material, and leave both unsaved.
        var part = p.Parts[0];
        var grams = part.Lines[0].Amount + 1.5m;        // change how much of its first material the part uses
        part.Lines[0].Amount = grams;
        var material = p.Materials[0];
        material.CostPerUnit += 0.001m;
        var price = material.CostPerUnit;
        Assert.True(p.PartsEdit.IsDirty);
        Assert.True(p.MaterialsEdit.IsDirty);

        // Something else reloads the app (a sync finishing, say): both edits are still there.
        await vm.RefreshAsync();
        Assert.Equal(grams, p.Parts[0].Lines[0].Amount);
        Assert.Equal(price, p.Materials[0].CostPerUnit);
        Assert.Contains("Unsaved changes kept", vm.Status);

        // Saving materials saves materials only; the part edit is still there and still unsaved.
        await p.SaveMaterialsCommand.ExecuteAsync(null);
        Assert.False(p.MaterialsEdit.IsDirty);
        Assert.Equal(price, vm.Services.Db.LoadMaterials().Single(m => m.Id == material.Model.Id).Prices.MaxBy(x => x.EffectiveFrom)!.CostPerUnit);
        Assert.True(p.PartsEdit.IsDirty);
        Assert.Equal(grams, p.Parts.Single(x => x.Model.Id == part.Model.Id).Lines[0].Amount);

        await p.SavePartsCommand.ExecuteAsync(null);
        Assert.Empty(vm.UnsavedNames());
        Assert.DoesNotContain("Unsaved", vm.Status);
        Assert.Equal(grams, vm.Services.Db.LoadParts().Single(x => x.Id == part.Model.Id).Versions.MaxBy(x => x.EffectiveFrom)!.Lines[0].Amount);

        // Typing a value and typing it back is not a change.
        var e = vm.Tax.Expenses[0];
        var amount = e.Amount;
        e.Amount = amount + 1;
        Assert.True(vm.Tax.ExpensesEdit.IsDirty);
        e.Amount = amount;
        Assert.False(vm.Tax.ExpensesEdit.IsDirty);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Rule_edits_are_kept_when_another_listing_is_clicked() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var p = vm.Products;
        var first = p.Listings.First(l => l.RuleCount > 0);
        var other = p.Listings.First(l => l != first);
        p.SelectedListing = first;
        Dispatcher.UIThread.RunJobs();
        p.Rules[0].Name = "Renamed in the test";
        Assert.True(p.RulesEdit.IsDirty);

        p.SelectedListing = other;                 // click another listing...
        Dispatcher.UIThread.RunJobs();
        Assert.True(p.RulesEdit.IsDirty);          // ...the edit is still pending
        await vm.RefreshAsync();                   // ...even across a reload
        p.SelectedListing = p.Listings.First(l => l.ListingId == first.ListingId);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Renamed in the test", p.Rules[0].Name);

        await p.SaveRulesCommand.ExecuteAsync(null);
        Assert.False(p.RulesEdit.IsDirty);
        Assert.Contains(vm.Services.Db.LoadRules(), r => r.ListingId == first.ListingId && r.Name == "Renamed in the test");
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Settings_refuse_fee_rates_that_add_up_to_100_percent() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var before = vm.Services.Db.LoadFeeRates().Count;
        vm.Settings.FeeVersions[0].OffsiteAdsPercent = 95m;
        await vm.Settings.SaveCommand.ExecuteAsync(null);
        Assert.Contains("100%", vm.Status);
        Assert.True(vm.Settings.Edit.IsDirty);                                   // nothing was saved
        Assert.All(vm.Services.Db.LoadFeeRates(), f => Assert.True(f.OffsiteAdsRate < 0.5m));
        Assert.Equal(before, vm.Services.Db.LoadFeeRates().Count);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Renaming_an_expense_category_takes_its_expenses_along() => Ui(async () =>
    {
        var (window, vm) = OpenDemo();
        var used = vm.Services.Db.LoadExpenses().GroupBy(x => x.Category).OrderByDescending(g => g.Count()).First();
        var row = vm.Tax.Categories.Single(c => c.Name == used.Key);
        row.Name = used.Key + " (renamed)";
        await vm.Tax.SaveCategoriesCommand.ExecuteAsync(null);
        var after = vm.Services.Db.LoadExpenses();
        Assert.Equal(used.Count(), after.Count(x => x.Category == used.Key + " (renamed)"));
        Assert.DoesNotContain(after, x => x.Category == used.Key);
        Assert.Contains(vm.Tax.Expenses, x => x.Category == used.Key + " (renamed)");
        window.Close();
    }, CancellationToken.None);
}

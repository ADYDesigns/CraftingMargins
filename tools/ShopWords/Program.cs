// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
//
// Stops a commit that would put the shop's own data into this public repository.
//
// Before each commit, git runs this (once it's installed: see "install" below).  It reads the
// real shop's data straight from the app's database on this computer: listing, order and
// transaction numbers, listing titles, part, material and cost-rule names, expense notes, the
// shop and user numbers.  Then it looks for any of them in the lines being committed and in the
// commit message.  If one is there, the commit is refused and the file and line are shown.
//
// Nothing from the shop is written anywhere: the list is made fresh each time and kept in memory.
// The numbers test in the repository (NoRealShopDataTests) covers the same ground for numbers
// on any computer, including GitHub's.
//
//   dotnet run --project tools/ShopWords -- install          turn the check on for this copy of the repository
//   dotnet run --project tools/ShopWords -- check-staged     what the pre-commit hook runs
//   dotnet run --project tools/ShopWords -- check-message F  what the commit-msg hook runs, F = the message file
//   dotnet run --project tools/ShopWords -- check-files P..  check whole files or folders (anything, e.g. release notes)
//   dotnet run --project tools/ShopWords -- count            how many words it found, without showing them
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using CraftingMargins.Data;
using Microsoft.Data.Sqlite;

return ShopWords.Run(args);

static class ShopWords
{
    public static int Run(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "install": return Install();
                case "check-staged": return Report(CheckStaged(), "commit");
                case "check-message" when args.Length == 2:
                    return Report(Check([("commit message", 0, File.ReadAllText(args[1]))]), "commit");
                case "check-files" when args.Length >= 2: return Report(Check(ReadFiles(args.Skip(1))), "files");
                case "self-test": return SelfTest();
                case "count":
                    var w = Load();
                    Console.WriteLine($"{w.Numbers.Count} numbers and {w.Texts.Count} names and titles from {w.Database}");
                    return 0;
                default:
                    Console.Error.WriteLine("Use: install | check-staged | check-message <file> | check-files <paths> | count");
                    return 2;
            }
        }
        catch (Exception ex)
        {
            // Fail closed: if the shop's data can't be read, nothing is let through unchecked.
            Console.Error.WriteLine("Shop data check couldn't run, so the commit was stopped: " + ex.Message);
            return 1;
        }
    }

    // ----- What counts as the shop's own data -----

    public sealed record Words(string Database, HashSet<string> Numbers, HashSet<string> Texts);

    private static string DataFolder()
    {
        var variable = Environment.GetEnvironmentVariable("CRAFTING_MARGINS_DATA");
        if (!string.IsNullOrWhiteSpace(variable)) return variable;
        if (DataLocation.ForCurrentUser().Read() is { } chosen && Directory.Exists(chosen)) return chosen;
        return new DocumentsAppPaths().DataFolder;
    }

    public static Words Load()
    {
        IAppPaths paths = new FolderAppPaths(DataFolder());
        if (!File.Exists(paths.DatabaseFile))
            throw new FileNotFoundException($"No shop database at {paths.DatabaseFile}. Set CRAFTING_MARGINS_DATA to the data folder.");

        var numbers = new HashSet<string>(StringComparer.Ordinal);
        var texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Number(object? value)
        {
            var s = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)?.Trim();
            if (s is { Length: >= 6 } && s.All(char.IsAsciiDigit)) numbers.Add(s);
        }
        void Text(object? value)
        {
            if (value is not string s) return;
            s = Normalize(s);
            if (s.Length >= 8 && !s.All(c => char.IsAsciiDigit(c) || c == ' ')) texts.Add(s);
            // Pieces of a long title ("Bag Hook, Heavy Duty | Fence Hanger") can be copied on their own.
            foreach (var piece in Regex.Split(s, @"\s*[,|:;/()\[\]–—]\s*|\s+-\s+"))
                if (piece.Trim().Length >= 12) texts.Add(piece.Trim());
        }

        var csb = new SqliteConnectionStringBuilder { DataSource = paths.DatabaseFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using (var db = new SqliteConnection(csb.ToString()))
        {
            db.Open();
            void Read(string sql, Action<SqliteDataReader> row)
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = sql;
                using var r = cmd.ExecuteReader();
                while (r.Read()) row(r);
            }
            Read("SELECT ListingKey, ListingId, Title FROM Listings", r => { Number(r[0]); Number(r[1]); Text(r[2]); });
            Read("SELECT OrderId FROM Orders", r => Number(r[0]));
            Read("SELECT TransactionId, OrderId, ListingId, ItemName, Sku FROM OrderItems", r => { Number(r[0]); Number(r[1]); Number(r[2]); Text(r[3]); Text(r[4]); });
            Read("SELECT OrderId, ListingId, LabelId, AdjustmentId, ShopId FROM StatementLines", r => { for (int i = 0; i < 5; i++) Number(r[i]); });
            Read("SELECT EntryId, ReferenceId, ShopId FROM LedgerEntries", r => { Number(r[0]); Number(r[1]); Number(r[2]); });
            Read("SELECT Name FROM Parts", r => Text(r[0]));
            Read("SELECT Name FROM Materials", r => Text(r[0]));
            Read("SELECT Name FROM MappingRules", r => Text(r[0]));
            Read("SELECT Vendor, Note FROM Expenses", r => { Text(r[0]); Text(r[1]); });
        }
        var settings = AppSettings.Load(paths);
        Number(settings.EtsyShopId); Number(settings.EtsyUserId); Number(settings.DataEtsyShopId);
        Text(settings.ShopName);
        if (settings.EtsyKeystring.Length >= 8) texts.Add(settings.EtsyKeystring);
        return new Words(paths.DatabaseFile, numbers, texts);
    }

    private static string Normalize(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    // ----- Looking for them -----

    private sealed record Hit(string Where, int Line, string Word, bool AlreadyPublic);

    private static List<Hit> Check(IEnumerable<(string File, int Line, string Text)> lines)
    {
        var words = Load();
        var hits = new List<Hit>();
        var numberPattern = new Regex(@"\d{6,}");
        foreach (var (file, line, raw) in lines)
        {
            var text = Normalize(raw);
            foreach (Match m in numberPattern.Matches(text))
                if (words.Numbers.Contains(m.Value)) hits.Add(new(file, line, m.Value, false));
            foreach (var t in words.Texts)
                if (text.Contains(t, StringComparison.OrdinalIgnoreCase)) hits.Add(new(file, line, t, false));
        }
        if (hits.Count == 0) return hits;
        // A word that the repository already has (the shop's name in the GitHub address, a material
        // like "Black PLA" that the demo shop also uses) is reported but doesn't stop the commit.
        var inRepository = AlreadyInRepository(hits.Select(h => h.Word).Distinct().ToList());
        return hits.Select(h => h with { AlreadyPublic = inRepository.Contains(h.Word) }).ToList();
    }

    private static HashSet<string> AlreadyInRepository(List<string> words)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in words)
        {
            var (code, output) = Git("grep", "-I", "-i", "-F", "-q", "-e", w, "HEAD");
            if (code == 0) found.Add(w);
            _ = output;
        }
        return found;
    }

    private static IEnumerable<(string, int, string)> CheckStagedLines()
    {
        var (code, diff) = Git("diff", "--cached", "--unified=0", "--no-color", "--no-ext-diff", "--text");
        if (code != 0) throw new InvalidOperationException("git diff failed: " + diff);
        string file = "";
        int line = 0;
        foreach (var l in diff.Split('\n'))
        {
            if (l.StartsWith("+++ ", StringComparison.Ordinal)) { file = l.StartsWith("+++ b/", StringComparison.Ordinal) ? l[6..] : l[4..]; yield return (file, 0, file); continue; }
            if (l.StartsWith("@@", StringComparison.Ordinal))
            {
                var m = Regex.Match(l, @"\+(\d+)");
                line = m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                continue;
            }
            if (l.StartsWith('+')) { yield return (file, line, l[1..]); line++; }
        }
    }

    private static List<Hit> CheckStaged() => Check(CheckStagedLines());

    private static IEnumerable<(string, int, string)> ReadFiles(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            var files = Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories) : [p];
            foreach (var f in files)
            {
                if (f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                string[] lines;
                try { lines = File.ReadAllLines(f); } catch (IOException) { continue; }
                if (lines.Any(l => l.Contains('\0'))) continue;      // a picture or other binary file
                yield return (f, 0, Path.GetFileName(f));
                for (int i = 0; i < lines.Length; i++) yield return (f, i + 1, lines[i]);
            }
        }
    }

    private static int Report(List<Hit> hits, string what)
    {
        foreach (var h in hits.Where(h => h.AlreadyPublic).DistinctBy(h => h.Word))
            Console.Error.WriteLine($"Note: \"{h.Word}\" is from your shop but is already in the repository ({h.Where}{(h.Line > 0 ? ":" + h.Line : "")}). Allowed.");
        var stop = hits.Where(h => !h.AlreadyPublic).ToList();
        if (stop.Count == 0) return 0;
        Console.Error.WriteLine();
        Console.Error.WriteLine(what == "commit"
            ? "STOPPED: this commit contains your shop's own data. Replace it with made-up values, then commit again."
            : "Found your shop's own data:");
        foreach (var h in stop)
            Console.Error.WriteLine($"  {h.Where}{(h.Line > 0 ? ":" + h.Line : " (file name)")}: \"{h.Word}\"");
        return 1;
    }

    /// <summary>
    /// Proves the check catches the shop's data, without showing any: stages a throwaway file with
    /// one real number and one real title, checks the staged lines, then unstages and deletes it.
    /// </summary>
    private static int SelfTest()
    {
        var w = Load();
        var (_, top) = Git("rev-parse", "--show-toplevel");
        var file = Path.Combine(top.Trim(), "ShopWords self-test.txt");
        var number = w.Numbers.First();
        var title = w.Texts.Where(t => t.Length >= 12).OrderBy(t => t, StringComparer.Ordinal).First();
        File.WriteAllText(file, $"a line with {number} in it\nand one with {title.ToUpperInvariant()} in it\n");
        try
        {
            Git("add", "-f", "--", file);
            var hits = CheckStaged().Where(h => !h.AlreadyPublic).ToList();
            bool numberCaught = hits.Any(h => h.Word == number), titleCaught = hits.Any(h => h.Word.Equals(title, StringComparison.OrdinalIgnoreCase));
            Console.WriteLine($"A real order or listing number: {(numberCaught ? "caught" : "MISSED")}.  A real title, in capitals: {(titleCaught ? "caught" : "MISSED")}.");
            return numberCaught && titleCaught ? 0 : 1;
        }
        finally
        {
            Git("rm", "-q", "--cached", "-f", "--", file);
            File.Delete(file);
        }
    }

    // ----- Turning it on -----

    private static int Install()
    {
        var (code, gitDir) = Git("rev-parse", "--git-path", "hooks");
        if (code != 0) throw new InvalidOperationException("Not inside a git repository.");
        var hooks = Path.GetFullPath(gitDir.Trim());
        Directory.CreateDirectory(hooks);
        const string run = "dotnet run --project tools/ShopWords -v q --";
        File.WriteAllText(Path.Combine(hooks, "pre-commit"),
            $"#!/bin/sh\n# Stops a commit that contains the shop's own data (tools/ShopWords).\nexec {run} check-staged\n");
        File.WriteAllText(Path.Combine(hooks, "commit-msg"),
            $"#!/bin/sh\n# Stops a commit whose message contains the shop's own data (tools/ShopWords).\nexec {run} check-message \"$1\"\n");
        Console.WriteLine($"Installed: {hooks}{Path.DirectorySeparatorChar}pre-commit and commit-msg.");
        var w = Load();
        Console.WriteLine($"It checks against {w.Numbers.Count} numbers and {w.Texts.Count} names and titles from {w.Database}.");
        return 0;
    }

    private static (int Code, string Output) Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("git couldn't be started.");
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        return (p.ExitCode, output.Result + error.Result);
    }
}

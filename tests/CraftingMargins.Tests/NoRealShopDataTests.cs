// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using System.Text.RegularExpressions;

namespace CraftingMargins.Tests;

/// <summary>
/// Keeps real Etsy numbers out of the code, tests and documents.  Etsy's listing, order (receipt),
/// transaction, shop and user numbers are all 8 digits or longer, and any one of them leads back
/// to a real shop.  So every number that long in the repository has to be visibly made up.
///
/// A made-up number in a test or comment should be one of these, so it reads as invented:
///   - the demo shop's listing numbers, which start with 7100 (7100001, 7100012345);
///   - a run like 12345 or 98765 (4123456789, 3987654321, 12345678);
///   - a round number ending in six zeros (1764000000, a date as Etsy's seconds).
/// Anything else has to be listed in <see cref="AllowedOthers"/>, with a reason.
///
/// Names and titles from the real shop are kept out by a separate check that runs before each
/// commit on the author's computer (tools/ShopWords): only that computer knows them.
/// </summary>
public class NoRealShopDataTests
{
    /// <summary>Long numbers that aren't Etsy numbers and don't fit the made-up patterns.</summary>
    private static readonly Dictionary<string, string> AllowedOthers = new()
    {
        ["20261119"] = "the demo shop's random seed (a date)",
    };

    // Text files only.  Pictures can't be read this way: README screenshots are of the demo shop.
    private static readonly HashSet<string> TextFiles = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".axaml", ".md", ".csproj", ".props", ".yml", ".yaml", ".json", ".xml", ".plist", ".manifest", ".sh", ".ps1", ".txt", ".csv", ".gitattributes" };
    // Build output and folders that are never committed.  The .sln file is left out because its
    // project numbers (GUIDs) are made by Visual Studio; .gitignore is GitHub's standard template.
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", ".idea", "bin", "obj", "publish", "publish-mac", "Private", "TestResults", "node_modules" };

    private static readonly Regex LongNumber = new(@"(?<![\w.])\d{8,}(?![\w])", RegexOptions.Compiled);

    public static bool LooksMadeUp(string number) =>
        number.StartsWith("7100", StringComparison.Ordinal)
        || number.Contains("12345", StringComparison.Ordinal)
        || number.Contains("98765", StringComparison.Ordinal)
        || number.EndsWith("000000", StringComparison.Ordinal)
        || AllowedOthers.ContainsKey(number);

    [Theory]
    [InlineData("7100012345", true)]
    [InlineData("4123456789", true)]
    [InlineData("3987654321", true)]
    [InlineData("1764000000", true)]
    [InlineData("20261119", true)]
    [InlineData("44172" + "83069", false)]     // shaped like a real listing number (split, or this file would fail its own check)
    [InlineData("35029" + "18476", false)]     // shaped like a real order number
    public void A_made_up_number_is_easy_to_tell_from_a_real_one(string number, bool madeUp) =>
        Assert.Equal(madeUp, LooksMadeUp(number));

    [Fact]
    public void Every_long_number_in_the_repository_is_made_up()
    {
        var root = RepositoryRoot();
        var found = new List<string>();
        foreach (var file in Files(root))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
                foreach (Match m in LongNumber.Matches(lines[i]))
                    if (!LooksMadeUp(m.Value))
                        found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: {m.Value}");
        }
        Assert.True(found.Count == 0,
            "These numbers look like real Etsy numbers. Use a made-up one (see NoRealShopDataTests):\n" + string.Join("\n", found));
    }

    private static IEnumerable<string> Files(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (TextFiles.Contains(Path.GetExtension(file)) || name == ".gitattributes") yield return file;
        }
        foreach (var sub in Directory.EnumerateDirectories(folder))
            if (!SkippedFolders.Contains(Path.GetFileName(sub)))
                foreach (var file in Files(sub)) yield return file;
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "CraftingMargins.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("CraftingMargins.sln wasn't found above " + AppContext.BaseDirectory);
    }
}

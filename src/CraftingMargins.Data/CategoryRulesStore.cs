// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using CraftingMargins.Core;

namespace CraftingMargins.Data;

/// <summary>
/// The user's own statement-category rules (categories.json in the data folder).
/// They are checked before the built-in rules, so new Etsy line types never need a new release.
/// </summary>
public static class CategoryRulesStore
{
    public static List<CategoryRule> Load(IAppPaths paths)
    {
        try
        {
            return File.Exists(paths.CategoryRulesFile) ? Categorizer.LoadRules(SafeFile.ReadAllText(paths.CategoryRulesFile)) : [];
        }
        catch (Exception ex)
        {
            Log.Write($"categories.json could not be read: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// The rules, to change and save again.  Unlike <see cref="Load"/> it never answers "none" for a
    /// file it couldn't read, because saving would then wipe out every rule in it: a file that is
    /// busy is an error, and one that makes no sense is first kept as categories.json.unreadable.
    /// </summary>
    public static List<CategoryRule> LoadForChange(IAppPaths paths)
    {
        if (!File.Exists(paths.CategoryRulesFile)) return [];
        var text = SafeFile.ReadAllText(paths.CategoryRulesFile);
        try { return Categorizer.LoadRules(text); }
        catch (System.Text.Json.JsonException ex)
        {
            SafeFile.KeepUnreadable(paths.CategoryRulesFile);
            Log.Write($"categories.json could not be read; it was kept as categories.json.unreadable: {ex.Message}");
            return [];
        }
    }

    public static void Save(IAppPaths paths, IEnumerable<CategoryRule> rules)
    {
        Directory.CreateDirectory(paths.DataFolder);
        SafeFile.WriteAllText(paths.CategoryRulesFile, Categorizer.SaveRules(rules));
    }

    /// <summary>Adds a rule for an exact statement Type + Title.</summary>
    public static void Add(IAppPaths paths, string type, string title, string category)
    {
        var rules = LoadForChange(paths);
        rules.RemoveAll(r => r.Type == type && r.TitleContains == title);
        rules.Insert(0, new CategoryRule(type, title, category, "Added from Needs Attention"));
        Save(paths, rules);
    }
}

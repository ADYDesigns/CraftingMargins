// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
namespace CraftingMargins.Data;

/// <summary>Reading and writing the app's small text files so a crash or a sync program can't cost what's in them.</summary>
public static class SafeFile
{
    /// <summary>Writes a new file beside the old one, then swaps it in: the old text or the new, never half of it.</summary>
    public static void WriteAllText(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// Reads a file, waiting up to half a second if another program (OneDrive, an antivirus) is holding it.
    /// Still held after that: the error is passed on, so the caller never mistakes "busy" for "empty".
    /// </summary>
    public static string ReadAllText(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return File.ReadAllText(path); }
            catch (IOException ex) when (attempt < 5 && ex is not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(100); }
        }
    }

    /// <summary>Keeps a copy of a file whose contents make no sense, before it's written over.</summary>
    public static void KeepUnreadable(string path) => File.Copy(path, path + ".unreadable", overwrite: true);
}

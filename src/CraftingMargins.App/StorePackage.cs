// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using System.Runtime.InteropServices;

namespace CraftingMargins.App;

/// <summary>Whether this copy was installed from the Microsoft Store, which then keeps it up to date.</summary>
public static partial class StorePackage
{
    private const int NoPackage = 15700;   // APPMODEL_ERROR_NO_PACKAGE: an ordinary program, not an installed package

    public static bool IsPackaged { get; } = OperatingSystem.IsWindows() && HasPackage();

    private static bool HasPackage()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) != NoPackage;
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFullName(ref uint length, IntPtr name);
}
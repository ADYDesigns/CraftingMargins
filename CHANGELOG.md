# Changelog

What changed in each version, newest first. Versions before the first public release were early test builds.

## 1.0.0 (December 28, 2026)

- **Cancelled orders are kept.** A cancelled order used to disappear, and the label you paid for could end up on other orders. It now stays on the Orders page, marked as cancelled, with what it cost you: the label, the packaging and, if the item is gone, what it cost to make. An order you refunded in full works the same way. Neither counts as a sale, so your order counts, averages and prices leave them out. Etsy doesn't say what happened to the item, so the app goes by whether a label was paid for, and you can change it on the order.
- **Your data is updated to a new layout** the first time you open this version, after a backup is made. Older versions can't open it after that. The next Etsy sync brings back the cancelled orders earlier versions removed.
- **Tables:** headings stop where the rows do when a table scrolls sideways.
- **Fractions of a cent:** showing a table rounded the numbers behind it, so an export or a total could be off by a fraction of a cent. Your saved data was never affected.
- **If Windows blocks the program:** the README and the steps in the .NET zip said the .NET version gets around Smart App Control. It doesn't always, because Smart App Control can block it too. They now say so, and explain what turning Smart App Control off means.
- **Getting ready for the Microsoft Store:** the app can now be built as a Store package. The Store will update that copy, so it doesn't check GitHub for new versions. There's also a [privacy policy](PRIVACY.md).

## 0.9.9 (December 21, 2026)

### Fixed
- **Restoring a backup could delete that backup first.** Restoring clears out the oldest backups, and it did so before reading the one you picked, so an older one could be gone before it was used. The one you pick is now always kept.
- **Restoring checks the file first.** An empty or damaged file, or one that isn't a Crafting Margins backup, is refused and nothing changes. Before, it replaced your data.
- **A new backup is checked before older ones are cleared out,** so a damaged or half-written backup never pushes a good one out. With backups set to 0, **Back up now** leaves the backups you already have alone, as Settings says.
- **Settings and category rules held by another program** (a sync program, for example) are no longer replaced with defaults.
- **Etsy sync:** an order cancelled on Etsy is removed even if the sync is cut off before it finishes.
- **Etsy files:** rows with no order or transaction number, quantities that can't be read, and amounts in another currency are refused with a message instead of being saved wrong.
- **Costs:** a material used in an earlier recipe of a part can't be deleted. Moving a listing's costs to its Etsy number happens completely or not at all. Names starting with -, +, = or @ come back unchanged when you bring your exported costs back in.
- **Moving the data folder:** a copy that is cut off is no longer mistaken for a complete one.

### Security
- Requests to Etsy never follow a redirect, so your keys can't be passed on to another address, and the sign-in ignores any answer that isn't for the sign-in you started.

## 0.9.8 (December 16, 2026)

- **A tidier .NET version for Windows.** Extracting the zip now gives one Crafting Margins folder with just the steps and a Program folder for the app's files. Extract it to `C:\` and make the desktop shortcut once, as the README's "If Windows blocks it" steps show. The shortcut can't come in the zip, because Smart App Control blocks shortcuts downloaded from the internet. If you set up the 0.9.7 .NET version, delete `C:\Crafting Margins`, extract this zip to `C:\`, and replace your shortcut's location with the new line in the README.
- **Wording:** the welcome screen and Settings ask "What do you make?", and the first choice reads "3D printed items" instead of "3D printing". Your choice is kept.

## 0.9.7 (December 14, 2026)

### New
- **If Windows blocks the program.** On computers with Smart App Control turned on, Windows blocks the download with no way to run it anyway. There's now a .NET version for those computers: install Microsoft's free .NET 10 Desktop Runtime once, extract the zip, and start it from a shortcut. The README's "If Windows blocks it" section has the steps, and the zip includes them too.
- **(none) in cost rules.** Each option in a cost rule now has **(none)** next to (any). It matches only sales that don't have that option, such as sales from before that option was added to the listing. Before, a rule for those older sales had to use (any), which also matched the new sales and counted their parts twice.

### Fixes
- **Table columns line up.** In every table, the cells after a stretching column sat a little to the left of their headings. They now sit under them. Number headings (Profit, Price, Fees and so on) are on the right, where the numbers end.
- **Orders:** the Ad column has a heading and sorts ad sales together. On **Sales outside Etsy**, Fees and Postage are no longer squeezed to a sliver at the normal window size.
- **Home:** the buttons under a warning's list, such as **Remove it from all sales**, did nothing if no row was picked. They now say "Nothing is selected" and what to click first.

## 0.9.6 (November 30, 2026)

A fix for anyone who imports Etsy's order files. Importing them could remove the cost from past sales.

- **Renamed options in order files.** When an option had been renamed on Etsy since an order ("Color" to "Shade color", say), importing the Sold Order Items file joined the old option onto the one before it, so no cost rule matched those sales. The old name is now read as an option of its own.
- **If it happened to you,** import your Sold Order Items file again with this version. Your cost rules were never changed and don't need editing. Sales that came only from the Etsy sync weren't affected.

## 0.9.5 (November 29, 2026)

### New
- **Ignore profit goal.** Right-click an option below your goal on Pricing to leave it out of the warnings, for something you sell at a loss on purpose. It stays on Pricing with a gray dot and its real numbers, and its costs and profit still count everywhere. An **Ignored** checkbox shows only these; right-click one to check it again. It stays ignored if the loss grows, and is checked again if the option is renamed on Etsy.
- **More room.** The blue bar at the top is gone: the tabs are in its place, with the attention button at the right (just the number on a narrow window). The Import button, which only worked while Home was showing, is gone too: the drop area on Home now always has **or choose files…**.
- **Listings while the Etsy API is connected** come from the sync. A dropped listings file isn't imported, and the app says so and where to find Sync now.

### Fixes
- **Create a part for this option** on a row that combines only some of an option's values (two of three colors, say) made a rule covering all of them, so a color with a rule of its own could be costed twice. It now makes a rule for each value the row has. If you used it in 0.9.4 on such a row, check that listing's rules.
- The Parts table no longer covers the buttons above it when a part has several materials; the page scrolls instead.
- Drop-down lists are as wide as their longest item, instead of changing width as they scroll.
- Wording: "Import files" instead of "Import Etsy files", since cost files are imported too, and a friendlier note about support.

## 0.9.4 (November 27, 2026)

### Fill in your costs with Excel
- **Cost workbook** on Products & Costs saves one Excel file to fill in: a page of instructions, then Materials, Parts and Cost rules sheets with drop-down lists for units, materials and parts.
- The Cost rules sheet already lists every listing, with its options spelled exactly as Etsy names them, and the option values that only past orders used. Buyers' personalization is never included.
- Drop the saved workbook on Home to bring it in. It goes through the same checks as the cost CSV files, and a mistake is reported with its sheet and row. Starter rows left empty are skipped.

### Easier to read tables
- **Pricing shows each result once.** Combinations of a listing that earn exactly the same, such as three colors at one price and cost, are one row: "Size: Small; Color: White, Silver or Black". Anything priced or costed differently keeps its own row, and every combination is still checked. The planned sale and the Excel export are grouped the same way.
- **Columns can be resized.** Drag the edge of a column heading in any table to widen it.
- **Parts needing attention.** A checkbox on the Parts tab shows only the parts that are missing something: nothing in them yet, a material with no price, or no machine time when you track it. The dot beside each part turns red for any of these, and hovering over it says what's missing.
- **Make a part from the pricing check.** Right-click an option that has no cost rule and choose **Create a part for this option**. It makes an empty part named after the listing and option, plus the cost rule linking that option to it (options a row combines, like colors, are left out of the rule), then opens the part on the Parts tab to fill in. Options that already have a cost show the menu item greyed out. **Open this listing's cost rules** is on the same menu.
- A part picked from elsewhere, like one just made from the pricing check, is scrolled into view on the Parts tab.
- **The window opens the way you left it:** maximized, or at its last size and place. A place that's no longer on any screen (a monitor unplugged) is ignored and the window is centred.
- An option whose parts add up to $0 (a part not filled in yet) shows on Pricing as having no cost yet, instead of a green dot with too high a profit.
- **Sort by the dot.** Click the empty heading above the green and red dots (Parts, Pricing, a listing's costs) to bring the red ones to the top.

### Fixes
- **Export costs no longer rounds.** Prices and amounts were written with two decimals, so a price of 0.018 per gram came back as 0.02 when the files were imported again. They are now written in full.
- **Shipping insurance** (Etsy's "Shipsurance Package Insurance" line) counts as shipping, on the same order as its label. Before, it was an unknown line and the month failed its self-test.
- **Card fees for orders that haven't shipped:** the Etsy sync now asks for every order's card fee, since Etsy charges it at the sale. Until Etsy has one, an unshipped order is no longer flagged for a missing processing fee; profit always uses the fee on the statement.

## 0.9.1 (November 27, 2026)

Fixes for connecting to Etsy. If you use the Etsy API, please update.

- **Sync now finishes.** Etsy sends one field in its payment ledger as a number where its documentation says text, which stopped every sync partway. The app now accepts either.
- **A sync that stops partway still shows what it saved.** Orders and listings pulled before a problem appear right away, without restarting the app.
- **Setting up your Etsy app:** Etsy asks for the callback URL only after the app is created. The steps in the app and the README now say to edit the app and add it once the keys appear.
- After a sync, the app says when the Monthly P&L still needs your monthly statement CSVs, and the Getting started checklist explains that Etsy's API doesn't provide statements.
## 0.9.0 (November 24, 2026)

The first public release.

### For any maker, not only 3D printing
- Materials have their own unit: grams, ounces, yards, milliliters, or "each" for things bought by the piece.
- A part is a recipe of several materials (a candle: wax, fragrance, a wick, a jar). Hardware is now ordinary materials priced each, with a name and a price history.
- Two kinds of time, both optional: machine time (a printer, laser or kiln) and your own hands-on time. Your own time can be given an hourly rate; it never counts in the tax summary.
- Pick what you make on the first-run screen. It sets starting points only: units, the names of your first expense categories, the examples in the hints.
- Screens say "materials", "components", "machine time" and "waste allowance" in place of printing terms.

### Numbers
- A shipping label bought up to a week before the package ships is matched to its order. Label adjustments follow their label. Label money that can't be matched is shown, not dropped.
- An order whose Offsite Ads fee was later credited back still counts as an ad sale.
- The tax summary says which costs it leaves out when supplies are counted as bought.
- Statement files can no longer silently shrink a month that is already stored.
- Amounts like `$-2.50` are read as negative; `2,50` is refused instead of being read as 250.

### Listings and costs
- Listings are stored by Etsy's listing number. A listings file no longer wipes prices from the API.
- Listings that haven't sold yet can be given cost rules.
- A listing can be marked as really costing $0 to make.
- Export your materials, parts and cost rules as CSV files, and bring them back by dropping them on Home.

### Safer
- Unexpected errors show a message and are logged; they no longer close the app.
- Unsaved edits are kept when something else reloads, marked next to each Save button, and asked about before closing.
- Backups are made on close only when something changed (keep 0 to 10, default 3) and include category rules and settings.
- Only one copy of the app can be open on a data folder.
- One Etsy shop per data folder.
- "Delete all data" empties the database and tells you where your backups are.

### Using it
- Import, refresh and sync run in the background.
- Date pickers; chart tooltips; a setting for the keyboard focus outline in tables; names for screen readers.
- Numbers follow the computer's regional format; month names stay in English.
- A first sync that is cut off carries on next time.

### Project
- Schema 1 is the database layout the first release ships with.
- The main window is split into one file per tab.
- A Mac app for Apple silicon and Intel Macs, with its own icon. It keeps the Etsy secrets in the login keychain. Every automated test passes on macOS.
- Every push is built and tested on Windows and macOS by GitHub.

## 0.7.0 and earlier

Test builds: CSV import, Monthly P&L with self-test, cost rules, the Etsy API sync, reports, pricing tools, expenses, the tax summary and the demo shop.

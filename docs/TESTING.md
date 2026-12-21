# Test report · Forma Closet 2.9.0

## Priority manager

- Planning tests cover model and slot overlap, indirect conflicts in additional slots, shared packages, rule ordering, the limits of 32-bit Penumbra priorities, protection and caller-supplied values. Randomized collections verify that order and ties survive compaction. Additional tests cover mod renames, draft order, history, migration and rule removal.
- Wardrobe tests use the production IPC adapter with simulated Penumbra and Glamourer responses. They verify matching preview and Keep values, changed base items, a stale collection, new locks and permissions, external priority edits, negative manual values, partial failure, a refused rollback, retry and priority-only Undo with unrelated toggles preserved.
- Assistant tests use a local MCP process and named pipe. They cover permission denial, stale requests, suggestions, rejected numeric rules, protected priorities, anonymous reports and remote edits. End-to-end testing with a real game and a signed-in chat remains open.
- Native ImGui tests exercise the priority window in English and German. Check both the planning screen and the redraw report in game. The offline test uses simulated mod ownership.

### In-game priority checklist

1. Run `/formacloset priorities`, choose an outfit and confirm that the displayed slots belong to the expected mods. Check a multi-slot package and a mod with more than one base item.
2. Protect one priority and lock another slot. Try an overlapping outfit. Check that the protected number and locked slot stay unchanged and that **Revert** restores the prior appearance.
3. Save rules, open the outfit again, check the active model after redraw and compare with Penumbra. Test **Keep** only in a collection you intend to change. Check **Undo** before trying another look.
4. For a tracked automatic priority, review normalization and cancel first. If you choose to apply, compare the affected numbers and toggles in Penumbra and exercise the separate Undo step.
5. Regenerate the client project and test priority suggestions with and without permission. Confirm the assistant cannot apply permanent changes.

## Changes covered in 2.1–2.8

- Body-specific base items and option groups, explicit choices, stale settings, duplicate slots, locked garments and preservation of existing drafts.
- Local thumbnail colors, similar-item search, occasion and style preferences, single-slot requests and pinned garments.
- Visible equipment, correction proposals, pose findings, scan cancellation, three-angle inspection and separate access for live Forma contact counts.
- Renamed items, suggested substitutes, unavailable equipment, dynamic context matching and user-initiated previews.
- Local lookbook isolation, invalid photos, recipe size and field limits, ambiguous imports, lost permissions, fit controls, a bounded correction budget and a fresh view after each visual correction.

Offline findings use test characters and local read-only assets. Check the drawn game model before keeping a fit change.

## What was checked

- A Release build of the plugin and its test runner against the local Dalamud API 15 libraries with .NET 10 x64 and warnings treated as errors.
- 45 fitting tests inherited from Mod Closet 2 and a standalone set of checks for garment eligibility, locking, outfit combinations, duplicate items, set conflicts, previous looks, migrations, privacy and the session lifecycle.
- The plugin constructor, handler registration, setup, shutdown and reloading with simulated Dalamud services. These checks cover separate commands and storage, event removal and absence of wardrobe writes during loading.
- The production dressing code against simulated Penumbra and Glamourer responses. Tests covered temporary gear, restore, refusals, a changed actor or collection, equipment-only undo and partial failure during Keep. If a later item is refused, the new workflow attempts to roll back earlier items. A failed restoration remains available for a retry.
- A real local named pipe, the bundled PowerShell stdio server and a synthetic wardrobe. Coverage included both protocol handshakes, 16 tool definitions, opt-in photo access, stale revisions, mismatched slots and selections, proposal-only mode, follow-up choices, fresh sessions, revocation and the absence of a permanent assistant action.
- Real Codex app-server discovery and calls to `closet_status`, `closet_search` and `closet_propose` with an isolated test project. Claude Code recognized the generated project file and passed a connection health check with the same server definition registered in a disposable test project. The Desktop configuration merge and backup were tested on temporary files.
- Native ImGui frames in English and German, including small windows and test clicks through wardrobe, comparison, temporary preview, cancel, revert, saving and confirming. The offline render harness uses substituted Windows fonts. Local browser checks cover an interactive tour at mobile and desktop widths.
- Color extraction on both generated studio backgrounds, all 13 color families, truncated files and malformed samples. The color estimator accepts the wardrobe generator's own baseline JPEG layout. It cannot reliably separate every trim, shadow or mannequin pixel.
- A read-only scan of a local Mod Closet 2 cache and installed garment definitions with a simulated character. The scan produced three sample combinations and verified their equipment requests without applying them. Actual availability depends on your mods, body, character and Penumbra collection.

## Compatibility checks in 2.0.1

- Eight regression cases cover a modded body, a game body, a game file swap, null and empty replies, a missing mod file and both states of the optional Glamourer design update.
- The API check verified the labels and signatures of 32 available IPC calls and three equipment flags against the libraries shipped with Penumbra 1.7.2.1 and Glamourer 1.7.1.3. That Glamourer build lacks the optional `Glamourer.UpdateDesign` channel. The check confirmed that Closet leaves it unused. The test reads assembly metadata without calling either running plugin.

## Combined release checks

- The logic suite exercises style memory, missing items, duplicate warnings, collections, alternate bases, mod option persistence and shape revisions. Native ImGui tests include changes to two toggles, selecting a different base, a linked three-look comparison without a chat and compact windows. The offline tour uses fixture pictures in place of live captures.
- Read-only game archive tests cover 125 stains and 29,058 equipment rows, including 5,894 with two dye channels and 94 with additional slot restrictions. New game versions can change these counts. Six palettes resolve against the installed game data.
- The combined run compiles both plugin assemblies. It exercises 57 wardrobe steps with simulated services, 273 connection checks and 99 RPC calls, including a paired preset, rejected changes, cancellation, stale permissions, camera restoration, temporary image comparison, confirmed Keep and coordinated undo. The counts cover different test scopes and overlap with the single-plugin run.
- A local wardrobe sample verified alternate base item selection and multi-group option changes. Previously saved outfits can reference pieces that are no longer available. A repair creates a new draft and keeps the original suggestion intact.

## What still needs an in-game check

The automated run does not exercise a live Dalamud session. No model was asked to generate an outfit in an authenticated chat. Real redraws, camera appearance, clipping, dyes, collection changes, hot reload, launching from in-game buttons and Claude Desktop startup remain unverified. The simulated checks cannot guarantee compatibility with every mod or other active plugin.

### New release checks

1. Try a garment with two base items. Pick the working one and its toggles. Remember it, revert and draft it again. Verify a different body and an older save stay independent.
2. Open a large preview and search for similar pieces. Check occasion, aesthetic, single-slot and anchored suggestions with one slot locked.
3. Try a look and wait for redraw. Check the visible equipment and pose reports. With Forma enabled, request three angles and live contacts. Correct an option, confirm the prior report clears, then recheck.
4. Save the look with a camera angle and a temporary fit. Revert, try again, revoke the fit permission and check that the base shape returns. Test continued fit only with a disposable collection and explicit confirmation.
5. Check full-screen restoration, save matching pins, reopen the lookbook, remove the photos and try a recipe import. Check that the exported recipe contains no picture, character ID or folder.
6. In a test wardrobe, verify a renamed garment, missing garment, unused list and duplicate warnings. Use one matching and one nonmatching dynamic assignment. Clothing should change only on request.
7. Regenerate the assistant workspace. Limit corrections to one. Ask for a view, a small change, a fresh view and a second change. Verify the last change is refused and only the player can Keep.

### First session

1. Use a personal test collection. Finish any other try-on. Open `/formacloset` on your own character, wait for the count, then inspect the shelves and a few thumbnails.
2. Lock a slot and add a favorite top to the draft. In **Stylist**, use **Mix outfits**. Check that the top appears in all options and the locked slot stays unchanged.
3. Choose a card. Check that the character stays as-is until you press **Try on**. Wait for the redraw, inspect the clothing and use **Revert**. Check that the original outfit, face and body are back.
4. Save an idea and open **Outfits → My outfits → Review**. Check one previous Mod Closet 2 outfit for skipped pieces. Confirm that the original remains in Mod Closet 2.
5. Connect one chat from `/formacloset setup`. Leave both optional permissions off. Ask the assistant to show three ideas. Verify that only suggestions appear. Allow garment photos for color requests. Enable assistant try-ons only if wanted.
6. Ask for a temporary preview, check the selected and previewed card, then disconnect. Verify that the assistant preview ends and the chat cannot reach the closed session.
7. Only if you want to test collection writes, review the **Keep** confirmation with a small outfit. After the redraw use **Undo**. Verify the original equipment and settings in the same Penumbra collection. If another plugin blocks restoration, stop further previews and check Glamourer and Penumbra first.
8. During a preview, open a piece with multiple base items. Check its automatic choice, change two options and try a palette in **Dye designer**. Check both channels where available. Save it into a collection, revert and reopen the saved version. Review **Check fit and conflicts** after the redraw.
9. With the optional Forma plugin, use `/forma closet` to grant wardrobe access. Link a saved shape to a copy of the outfit. Confirm that a try-on temporarily changes the shape and **Revert** restores the previous appearance. Start a new try-on, disable wardrobe access and check that both parts of the preview end.
10. Enable body views in Forma, keep Closet chat off and pin three try-ons in **Studio**. Verify that the gallery clears on close or loss of the view session. With a trusted chat, grant only the needed permissions in both plugins and check each requested angle and restoration. Only test linked Keep and undo on an outfit and collection you intend to change.
11. Close the plugin, reopen it and check that stylist permissions are off. Review the Dalamud log for load, draw or IPC errors.

## Reproducing the offline checks

In the source tree, run `.\Build.ps1` from PowerShell 7 with the .NET 10 SDK and Dalamud development libraries available. Use `-Mcp` to add local named-pipe tests and `-Render` to create the private tour with icon fallbacks. `-Clients` also needs Codex CLI and Claude Code installed. Client tests use temporary directories and do not send a chat prompt. The ZIP builder verifies the manifest, reads back every entry and compares it with its source. It excludes local tests' runtime data, rendered previews, wardrobe contents, profiles and generated assistant projects.

To include the IPC check, supply the two trusted API DLLs in their original plugin folders along with their dependencies.

```powershell
.\Build.ps1 -PenumbraApi 'path/to/Penumbra.Api.dll' -GlamourerApi 'path/to/Glamourer.Api.dll'
```

Use `-Sqpack` with the local game archive folder to check item and dye metadata. With both source trees side by side, run the additional combined test in PowerShell from the Forma Closet root.

```powershell
dotnet build tests/ClosetTests/ClosetTests.csproj -c Release -warnaserror -p:WithForma=true
dotnet tests/ClosetTests/bin/Release/net10.0-windows/ClosetTests.dll
```

The test looks for a sibling directory named `Forma`. Supply `-p:FormaRoot=...` for another location. Neither shipped DLL references the other assembly. To verify the standalone tour after `-Render`, run `node tests/TourSmoke.cjs` with `playwright-core` and Edge or Chrome available.

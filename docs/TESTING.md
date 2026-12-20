# Forma Closet 1.0 development build

## What was checked

- A Release build of the plugin and its test runner against the local Dalamud API 15 libraries with .NET 10 x64 and warnings treated as errors.
- 45 fitting tests inherited from Mod Closet 2 and a standalone set of checks for garment eligibility, locking, outfit combinations, duplicate items, set conflicts, previous looks, migrations, privacy and the session lifecycle.
- The plugin constructor, handler registration, setup, shutdown and reloading with simulated Dalamud services. These checks cover separate commands and storage, event removal and absence of wardrobe writes during loading.
- The production dressing code against simulated Penumbra and Glamourer responses. Tests covered temporary gear, restore, refusals, a changed actor or collection, equipment-only undo and partial failure during Keep. If a later item is refused, the new workflow attempts to roll back earlier items. A failed restoration remains available for a retry.
- A real local named pipe, the bundled PowerShell stdio server and a synthetic wardrobe. Coverage included both protocol handshakes, eight tool definitions, opt-in photo access, stale revisions, mismatched slots and selections, proposal-only mode, follow-up choices, fresh sessions, revocation and the absence of a permanent assistant action.
- Real Codex app-server discovery and calls to `closet_status`, `closet_search` and `closet_propose` with an isolated test project. Claude Code recognized the generated project file and passed a connection health check with the same server definition registered in a disposable test project. The Desktop configuration merge and backup were tested on temporary files.
- Native ImGui frames in English and German, including small windows and test clicks through wardrobe, comparison, temporary preview, cancel, revert, saving and confirming. The offline render harness uses substituted Windows fonts. Local browser checks cover an interactive tour at mobile and desktop widths.
- Color extraction on both generated studio backgrounds, all 13 color families, truncated files and malformed samples. The color estimator accepts the wardrobe generator's own baseline JPEG layout. It cannot reliably separate every trim, shadow or mannequin pixel.
- A read-only scan of a local Mod Closet 2 cache and installed garment definitions with a simulated character. The scan produced three sample combinations and verified their equipment requests without applying them. Actual availability depends on your mods, body, character and Penumbra collection.

## What still needs an in-game check

The build has not been loaded in a live Dalamud session for this release. No model was asked to generate an outfit in an authenticated chat. Real redraws, camera appearance, clipping, dyes, collection changes, hot reload, launching from in-game buttons and Claude Desktop startup remain unverified. The simulated checks cannot guarantee compatibility with every mod or other active plugin.

### First session

1. Use a personal test collection. Finish any other try-on. Open `/formacloset` on your own character, wait for the count, then inspect the shelves and a few thumbnails.
2. Lock a slot and add a favorite top to the draft. In **Stylist**, use **Mix outfits**. Check that the top appears in all options and the locked slot stays unchanged.
3. Choose a card. Check that the character stays as-is until you press **Try on**. Wait for the redraw, inspect the clothing and use **Revert**. Check that the original outfit, face and body are back.
4. Save an idea and open **Outfits → My outfits → Review**. Check one previous Mod Closet 2 outfit for skipped pieces. Confirm that the original remains in Mod Closet 2.
5. Connect one chat from `/formacloset setup`. Leave both optional permissions off. Ask the assistant to show three ideas. Verify that only suggestions appear. Allow garment photos for color requests. Enable assistant try-ons only if wanted.
6. Ask for a temporary preview, check the selected and previewed card, then disconnect. Verify that the assistant preview ends and the chat cannot reach the closed session.
7. Only if you want to test collection writes, review the **Keep** confirmation with a small outfit. After the redraw use **Undo**. Verify the original equipment and settings in the same Penumbra collection. If another plugin blocks restoration, stop further previews and check Glamourer and Penumbra first.
8. Close the plugin, reopen it and check that stylist permissions are off. Review the Dalamud log for load, draw or IPC errors.

## Reproducing the offline checks

In the source tree, run `.\Build.ps1` from PowerShell 7 with the .NET 10 SDK and Dalamud development libraries available. Use `-Mcp` to add local named-pipe tests and `-Render` to create the private tour with icon fallbacks. `-Clients` also needs Codex CLI and Claude Code installed. Client tests use temporary directories and do not send a chat prompt. The ZIP builder verifies the manifest, reads back every entry and compares it with its source. It excludes local tests' runtime data, rendered previews, wardrobe contents, profiles and generated assistant projects.

# Forma Closet 2.0.1

An independent Dalamud development plugin based on Mod Closet 2 v0.8.1.0, with Forma's dark interface, a clothing picker and an optional stylist for Codex and Claude. English and German are available in Settings. Forma Closet has its own command, configuration, working directory and Penumbra temporary-settings key. You can keep Forma and Mod Closet 2 installed.

## Install via Dalamud

Enable **Penumbra** and **Glamourer**. In `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, paste this URL, press **+**, enable the entry and save.

```text
https://raw.githubusercontent.com/Coasted-create/FormaPlugins/main/repo.json
```

Open `/xlplugins`, search for **Forma Closet**, install it and run `/formacloset`. Right-click the installed plugin and select **Always auto-update** for automatic updates. Disable any development copy first. If you already added the [Forma](https://github.com/Coasted-create/Forma) feed, you can skip adding it again. The two plugins work independently.

## What's new in 2.0.1

The fit checker now asks Penumbra for the body model in your active collection. If Penumbra cannot resolve the model or the file is missing, the check reports it as unavailable. Closet also checks whether Glamourer supports updating a design in place before requesting it. Try-on and Keep work independently of that optional function.

## What you can do in 2.0

| Task | How to do it |
| --- | --- |
| Fix a missing garment | Try the outfit, right-click the piece and open **Mod options**. Choose the correct **Base item** and enable the required toggles. A game item can have several versions with different mod coverage. |
| Check fit | Expand **Check fit and conflicts** on a proposal. Review hidden slots, competing packages, body choices and potential overlaps. Wait for the redraw and look in game. A warning is an estimate. |
| Design colors | Expand **Dye designer** during a try-on. Choose one of six palettes and **Try palette**. Open a piece to change its individual dye channels. Mod materials may override game colors. |
| Compare outfits | In **Outfits**, select up to three saved looks with the images button and click **Compare**. In **Studio**, zoom, filter by slot or enlarge one choice. You can compare the same clothes with different toggles, dyes or shapes. |
| Organize looks | Search and filter collections. Use the pencil to edit notes, name and collection. **Edit this outfit** brings the pieces and their settings into the draft. Save a new copy or explicitly confirm a replacement. |
| Repair a saved look | **Find replacements** appears when a piece is unavailable or locked. Choose an unlocked slot. A new draft retains the available pieces. Pick the missing garment and save a new look. |
| Personalize suggestions | **Like** and **Less like this** affect future suggestions. A successful Keep counts toward wear frequency. Trying a look has no effect on preference. Pause or clear memory in Settings. |
| Review the wardrobe | **Settings → Wardrobe check** lists possible duplicates and problems such as missing base items. It does not delete or merge mods. |

## Combine clothing and a Forma preset

Install [Forma 2.9](https://github.com/Coasted-create/Forma) with Customize+ if you want to pair a look with a character shape. Open `/forma closet`, allow wardrobe access and save a whole-character preset. Pick its exact revision in **Stylist** or **Studio**, then use **Try on**. **Save** records that link together with your clothing choices, explicit toggles, base versions, accessories and dyes. Under **Check fit and conflicts**, Closet checks the shape revision and, when available, the current skeleton and body model tags. If the preset changes or becomes unavailable, choose it again or switch to **Clothing only**.

**Revert** restores the previous preview. **Keep** confirms both the equipment and the shape worn by Forma. An open Forma editor returns to the current draft and wears the saved shape after the editor closes. Undo checks the original player and collection and the expected Forma preset revision. Keep both plugins loaded until the change finishes.

**Studio → Compare try-ons** uses the body views enabled in Forma’s live editor. Press **Pin try-on** after each redraw. Keep up to three views of the equipped character in memory. An enabled Closet chat is optional for manual pins. The gallery clears on close or when the Forma view session changes. It never writes these pictures to your saved outfits. Frame away from other players and private text.

## Manual installation and first steps

1. Enable Penumbra and Glamourer. Open the game on your own character, outside combat, duties and GPose.
2. Keep the extracted folder in a stable location. In Dalamud settings, open **Experimental → Dev Plugin Locations** and add the path to **FormaCloset.dll**. Leave **FormaCloset.json** next to it. Enable **Forma Closet** under the development plugins in `/xlplugins`.
3. Run `/formacloset` and let the library finish reading. A large collection can take a while on first use. End any active try-on in another wardrobe plugin before previewing here.
4. Click a clothing card to add or remove a piece. Right-click for color swatches, tags, favorites, exclusions and replacement. A padlock protects the item you are already wearing in that slot. Use **Clear draft** when you want the stylist to start from scratch.
5. Under **Stylist**, use **Mix outfits** to make local combinations, or set up a chat below. Select A, B or C to compare the proposed pieces. **Edit this outfit** brings them into your draft.

### Try, save or keep

The **Color** filter uses local estimates from the wardrobe's own JPEG thumbnails. Wait for the first pass to finish. A piece can match more than one color, including trim, shadows and the mannequin. Right-click for approximate hex values. These estimates do not change dyes.

- **Try on** requests a temporary preview for your character. Wait for the redraw and check the result in game. **Revert** or closing the main window ends the try-on.
- **Save** records the clothing choices in **Outfits → My outfits**. Review a saved look before trying it on again.
- **Base item** appears in Mod options when a piece has multiple equipment variants. Automatic prefers the variant targeted by the mod’s IMC group within the chosen model set. During a try-on, pick another item to test it. Save remembers your selection by game item ID.
- **Mod options** appear in the detail view. Click an outfit piece on the right or right-click its wardrobe card. Start a try-on to adjust toggles, designs, sizes and materials. All pieces from one mod share its settings. Reset restores one group. Revert cancels the preview. Save stores explicit choices with the outfit, and Keep applies the preview after confirmation. Open in Penumbra goes directly to the mod. Edits made in Penumbra follow Penumbra’s own persistence rules.
- **Outfits → History** keeps the latest 100 stylist suggestions and local mixes on this PC. Choose **Review** to see a look, then **Save** to keep a permanent copy in **My outfits**. Check any skipped pieces before saving. The trash button removes that history entry after confirmation.
- **Keep** opens a second confirmation listing the pieces in the preview. Confirming changes your active Penumbra collection and Glamourer equipment. A shared collection can also affect other actors that use it. Use a personal collection for private changes. The history button undoes the most recent studio outfit when available on the same character and collection. Forma Closet attempts to restore the previous outfit if a piece is refused. If the panel reports an incomplete restoration, check the collection and use Undo to retry.
- **Settings → More tools** opens the full manual closet for dyes, detailed fitting, mod options, organization, the character overlay and advanced looks. Those tools have their own actions and prompts. They stay outside the assistant's controls.

## Ask Codex or Claude

**Upgrading from 1.x** — Run setup once for the 2.0 client. The old project still has the old tool definitions. Use the new Closet project for one conversation about both character design and clothing.

1. Open `/formacloset setup`. Choose **Codex**, **Claude Code** or **Claude Desktop**. PowerShell 7 runs the local bridge. Forma Closet looks for an installed or bundled copy.
2. Use **Open Codex** or **Open Claude Code**. Review the project and allow its `forma_closet` MCP server when prompted. If opening the app fails, choose **Prepare project only**, copy the folder path, then open that project in your client. Start a chat there. A chat opened elsewhere may have a different set of tools.
3. For **Claude Desktop**, confirm **Add server** in Forma Closet and fully quit and reopen Claude Desktop. The wizard preserves the other entries, backs up an existing configuration before updating it and leaves an unrelated existing `forma_closet` entry alone. **Prepare project only** generates an example configuration for manual setup.
4. Click **Enable stylist** and leave Forma Closet open. The first call should be `closet_status`. You can separately permit **Share garment photos** and **Allow temporary try-ons** for this session. Both start off. With Forma installed, additional switches let you share saved shapes, request character views or allow temporary character edits. Enable matching permissions inside Forma.
5. Ask in your chosen chat. For example, “Use Forma Closet to pick three elegant evening looks from my wardrobe. Keep my boots, use my favorites and explain each choice. Show them in the plugin.” Lock the boots in Forma Closet to enforce the request. To see the second choice on your character, click **Try on** or allow previews and ask “Try on B.”
6. Click **Disconnect**, use `/formacloset off` or close the main window to stop access. Inactivity for 30 minutes also ends it. Assistant previews end on disconnect.

**What you share** — While enabled, local software on your Windows account can request eligible wardrobe details, current eligible clothing, favorites, style preferences and compatible Forma Closet saves. Tool results go to the chat client and can reach its provider. Garment photos are generated thumbnails. With separate Forma permissions, a client can request cropped game images, inspect saved shapes or request temporary layer edits. A crop can include the scene, other players or UI. The assistant has no tool for Keep, saving or deleting outfits, commands or general file access. Only enable access when you want to use it. [Read the full connection guide](docs/STYLIST.md).

## Existing library

On first run the plugin reads compatible shelf assignments, hidden pieces, versions, fit choices, language and photo preferences from Mod Closet 2 if present. It can reuse matching generated garment photos. It keeps its own edits separate. **Outfits → Mod Closet 2** opens compatible clothing from older looks for review. Check the skipped count before using a partial look. Original looks, job links, ownership records and undo history stay in the other plugin. Advanced dye or appearance settings from a previous look are not transferred through the stylist.

The main wardrobe limits selection to detected equipment and accessories. Mixed packages with customization, body, hair, unrelated files or uncertain metadata can be unavailable. A garment's shelf describes what it is. Its slot describes where it equips. One package can involve several slots. Body tags are estimates. Check fit, color and clipping in game. Missing thumbnails can appear as icons while previews are generated.

## Commands

| Command | Action |
| --- | --- |
| `/formacloset` | Toggle the wardrobe |
| `/formacloset stylist` | Open the outfit comparison |
| `/formacloset studio` | Open the comparison studio |
| `/formacloset outfits` | Review saved outfits |
| `/formacloset setup` | Choose a chat and manage access |
| `/formacloset off` | Stop assistant access |
| `/formacloset tools` | Open advanced manual tools |
| `/formacloset rescan` | Refresh the library |

## Development

Windows x64, .NET 10, Dalamud API 15. Build from the source directory in PowerShell 7 with `.\Build.ps1`. The project reads Dalamud libraries from `DALAMUD_HOME` or the usual XIVLauncher developer folder. Optional switches are `-Mcp` for isolated pipe and protocol tests, `-Clients` for local client discovery, `-Render` for native UI renders and `-Sqpack` to test dyes and equipment against a local game archive. Tests and private previews stay outside the release archive. See LICENSE and NOTICE for attribution. This development build requires an in-game check before you rely on it for permanent changes.

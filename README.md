# Forma Closet 2.9.1

Ask Codex or Claude for **up to 15 suggestions in one request**. Jump between groups A–C through M–O in Stylist or Studio. Each group uses the same board, and changing pages leaves your current try-on alone. For local suggestions, set the count beside **Mix outfits**. The default is three. Fewer looks may be available with your current locks or filters.

After updating, regenerate your assistant project in `/formacloset setup` and reopen it in a new chat to load the expanded tool limits.

An independent Dalamud development plugin based on Mod Closet 2 v0.8.1.0, with Forma's dark interface, a clothing picker and an optional stylist for Codex and Claude. English and German are available in Settings. Forma Closet has its own command, configuration, working directory and Penumbra temporary-settings key. You can keep Forma and Mod Closet 2 installed.

## Install via Dalamud

Enable **Penumbra** and **Glamourer**. In `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, paste this URL, press **+**, enable the entry and save.

```text
https://raw.githubusercontent.com/Coasted-create/FormaPlugins/main/repo.json
```

Open `/xlplugins`, search for **Forma Closet**, install it and run `/formacloset`. Right-click the installed plugin and select **Always auto-update** for automatic updates. Disable any development copy first. If you already added the [Forma](https://github.com/Coasted-create/Forma) feed, you can skip adding it again. The two plugins work independently.

## Priority manager in 2.9

Open **Priorities** in the outfit panel or run `/formacloset priorities`. No setup is needed for local use. Updating the plugin does not reorganize a collection.

1. Choose an outfit or build a draft. The **Outfit** tab shows each mod's current and proposed priorities. A Penumbra mod has one priority across all of its slots.
2. Select a row to compare competing mods. A shared model set is stronger evidence than a possible slot overlap. **Try on**, wait for the redraw and check which mod actually appears. If the vanilla item is visible or a lower-priority mod appears, check the base item, option groups and variant first. Changing priority cannot activate a missing file.
3. Pick a rule and choose **Apply to outfit**. A live try-on updates temporarily. **Save** records the rules locally with the outfit. **Keep** confirms the reviewed values in the active collection. Changed priorities, locks, player or collection can require a new preview. **Revert** ends a try-on.
4. Use **Rules & protection** to search clothing, protect a priority or save a default. Protection takes precedence over an outfit override. An override takes precedence over the mod default. **Use default** removes an outfit override.

| Rule | Effect |
| --- | --- |
| Automatic | Aim above relevant competing clothing within the range. Preserve higher existing values. |
| Foreground | Prefer the upper end of the range for this mod. |
| Background | Prefer the low end, even when this lowers a previous priority. |
| Keep current | Use the existing Penumbra value. |
| Exact value | Use a number from −9999 to 9999, subject to protection. |

The initial automatic range is **1000–1999**. Choose at least ten consecutive values between 0 and 9999. Closet stops raising at the limit and reports unresolved conflicts. A mod already above the range can retain its value. Ties and optional files need a visual check. The clothing manager excludes body, skin, hair, mixed packages and unclassified mods from its writes. Per-outfit priorities stay in local saves and history. Shared recipe codes leave priority choices to the recipient. An explicit priority lock preserves a mod's number. Use a slot lock to keep the clothing itself. The separate **More tools** workflow retains its own preview and layering behavior.

**Normalize → Review changes** shows a list before anything is written. **Apply changes** lowers up to 48 eligible priorities at a time, retaining the relative order and ties in every affected slot. Only automatic numbers tracked by Closet since 2.9 on the same player, collection and unchanged mod are eligible. Manual, externally changed, inherited, protected and temporary values are skipped. A new installation may have nothing to normalize. The footer's **Undo** restores the previous numbers without changing equipment or option groups. Resolve any failed restoration before continuing.

**Optional AI help** is off by default. Regenerate the assistant workspace in `/formacloset setup`, start a new client session and enable **Allow priority suggestions**. Ask the assistant to inspect a proposed outfit, identify the likely cause and suggest an order. Permanent changes require the player's own confirmation. See [the stylist guide](docs/STYLIST.md) and [test coverage](docs/TESTING.md).

## Styling workflow through 2.8

To try the styling workflow, start in **Wardrobe**. Choose a piece you like, add it to your draft, then use **Mix outfits** with an occasion and an aesthetic. Pick a suggestion and **Try on**. Check the visible slots after the redraw. **Revert** ends the preview. Only use **Keep** if you want to update the active collection and equipment.

| Milestone | What to try |
| --- | --- |
| 2.1 · Working setups | Right-click a piece and open **Mod options**. Choose the correct base item, size and toggles. Once it looks right, press **Remember working setup**. Verified choices from Keep can also be reused for this body. Disable learning, forget one setup or clear the saved setups in Settings. |
| 2.2 · Visual wardrobe | Open a larger preview or use **Find similar pieces**. Local thumbnail analysis adds visual tags, color and silhouette estimates. |
| 2.3 · Stylist | Choose an occasion, an aesthetic, one slot or a full outfit. Draft pieces, preferences and locks constrain the results. |
| 2.4 · Inspection | Review missing or unexpected equipment after redraw and try suggested corrections. With Forma camera access, use **Inspect front, side and back** to replace the current pins with three angles. |
| 2.5 · Fit | Choose **Check fit across poses**. Review affected areas and try a compatible option or another base. The estimates can miss clipping or flag intentional seams. |
| 2.6 · Wardrobe tools | **Find replacements** can recognize a renamed folder or suggest a similar piece. Check the draft before saving. Review unused clothes and possible duplicates without deleting mods. |
| 2.7 · Dynamic outfits | In **Outfits → Dynamic outfits**, add a job, location, weather or activity condition. All selected conditions must match. A match suggests a look. You choose whether to try it. |
| 2.8 · Fashion Studio | Switch to **Full screen**, compare up to three looks, save pictures to your local lookbook or share a recipe. |

**Copy outfit recipe** includes garment and maker names, selected equipment, settings, dye IDs, temporary fit and view angle. **Paste recipe** checks availability, locks and ambiguous names before you preview anything. Recipients need the same mods. Send a Forma character package separately if you want to share a shape. Neither code includes your lookbook pictures.

## Equipment checks

The fit checker now asks Penumbra for the body model in your active collection. If Penumbra cannot resolve the model or the file is missing, the check reports it as unavailable. Closet also checks whether Glamourer supports updating a design in place before requesting it. Try-on and Keep work independently of that optional function.

## Common tasks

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

Install [Forma 3.6](https://github.com/Coasted-create/Forma) with Customize+ if you want to pair a look with a character shape. Open `/forma closet`, allow wardrobe access and save a whole-character preset. Pick its exact revision in **Stylist** or **Studio**, then use **Try on**. **Save** records that link together with your clothing choices, explicit toggles, base versions, accessories and dyes. Under **Check fit and conflicts**, Closet checks the shape revision and, when available, the current skeleton and body model tags. If the preset changes or becomes unavailable, choose it again or switch to **Clothing only**.

**Revert** restores the previous preview. **Keep** confirms both the equipment and the shape worn by Forma. An open Forma editor returns to the current draft and wears the saved shape after the editor closes. Undo checks the original player and collection and the expected Forma preset revision. Keep both plugins loaded until the change finishes.

**Studio → Compare try-ons** uses the body views enabled in Forma’s live editor. Press **Pin try-on** after each redraw. Keep up to three views of the equipped character in memory. An enabled Closet chat is optional for manual pins. The gallery clears on close or when the Forma view session changes. Frame away from other players and private text.

**Save to lookbook** is the explicit option to store matching pins for a saved look on this PC. Use **Delete photos** to remove them. Saved lookbook photos stay out of chat and exported codes.

For outfit-specific shaping, also enable **Allow temporary outfit fit adjustments** in Forma. Under **Temporary outfit fit** in Closet, choose small offsets for chest, waist, hips, thighs or tail. **Apply to look** sets them for this outfit. Use **Save** for later reuse. Keep removes the temporary fit unless you choose **Continue temporary fit while worn**. Continued fit ends when the outfit changes or Closet closes. It leaves the original Forma layers and Customize+ profile intact.

## Manual installation and first steps

1. Enable Penumbra and Glamourer. Open the game on your own character, outside combat, duties and GPose.
2. Keep the extracted folder in a stable location. In Dalamud settings, open **Experimental → Dev Plugin Locations** and add the path to **FormaCloset.dll**. Leave **FormaCloset.json** next to it. Enable **Forma Closet** under the development plugins in `/xlplugins`.
3. Run `/formacloset` and let the library finish reading. A large collection can take a while on first use. End any active try-on in another wardrobe plugin before previewing here.
4. Click a clothing card to add or remove a piece. Right-click for color swatches, tags, favorites, exclusions and replacement. A padlock protects the item you are already wearing in that slot. Use **Clear draft** when you want the stylist to start from scratch.
5. Under **Stylist**, use **Mix outfits** to make local combinations, or set up a chat below. Select a card from A through O to compare the proposed pieces. **Edit this outfit** brings them into your draft.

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

**After updating**, run setup again for the 2.9 client. A previously generated project keeps its original tool definitions. Use the new Closet project for one conversation about both character design and clothing.

1. Open `/formacloset setup`. Choose **Codex**, **Claude Code** or **Claude Desktop**. PowerShell 7 runs the local bridge. Forma Closet looks for an installed or bundled copy.
2. Use **Open Codex** or **Open Claude Code**. Review the project and allow its `forma_closet` MCP server when prompted. If opening the app fails, choose **Prepare project only**, copy the folder path, then open that project in your client. Start a chat there. A chat opened elsewhere may have a different set of tools.
3. For **Claude Desktop**, confirm **Add server** in Forma Closet and fully quit and reopen Claude Desktop. The wizard preserves the other entries, backs up an existing configuration before updating it and leaves an unrelated existing `forma_closet` entry alone. **Prepare project only** generates an example configuration for manual setup.
4. Click **Enable stylist** and leave Forma Closet open. The first call should be `closet_status`. You can separately permit **Share garment photos** and **Allow temporary try-ons** for this session. Both start off. With Forma installed, additional switches let you share saved shapes, request character views or allow temporary character edits. Enable matching permissions inside Forma.
5. Ask in your chosen chat. For example, “Use Forma Closet to pick three elegant evening looks from my wardrobe. Keep my boots, use my favorites and explain each choice. Show them in the plugin.” Lock the boots in Forma Closet to enforce the request. To see the second choice on your character, click **Try on** or allow previews and ask “Try on B.”
6. Click **Disconnect**, use `/formacloset off` or close the main window to stop access. Inactivity for 30 minutes also ends it. Assistant previews end on disconnect.

For a review, ask “Try my second suggestion, inspect it from the front, side and back and check the fit across poses. Make one small correction if needed, then show me the result and stop.” Enable only the permissions you want to use. **Live corrections** limits changes to an active assistant preview. The default is three per session. Set zero for previews without live corrections.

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

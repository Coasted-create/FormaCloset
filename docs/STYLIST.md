# Using the stylist

Forma Closet runs inside Dalamud. The chat continues in Codex or Claude. The plugin never asks for an API key. The local bridge speaks MCP on standard input and output and uses a named pipe for each request. It opens no HTTP port. The client you choose controls model access and any remote processing of tool results.

## First connection

1. Open `/formacloset setup` on your character. Wait for the wardrobe to finish indexing. Use **Prepare project only** if you prefer to inspect the generated files before opening the client.
2. Open the project for your client. The setup panel can copy the project path. It lives under `%LOCALAPPDATA%\FormaCloset\Assistant`. Repeated setup reuses an identical project. Changed helper files cause a fresh project to be created alongside the existing one.
3. Trust the project and allow the `forma_closet` server after reviewing it. Use **Enable stylist** in the plugin. Keep the main window open. The status shows the last tool and the number of calls.
4. Ask the chat to run `closet_status` and tell you how many pieces it can use. If the wardrobe is still loading, wait for the in-game count. Try a styling request. Compare the results in **Stylist**.

| Client | Configuration | Starting a chat |
| --- | --- | --- |
| Codex | Project-local `.codex/config.toml` and `AGENTS.md` | Open the generated project in Codex or launch Codex CLI in that directory. |
| Claude Code | Project-local `.mcp.json` and `CLAUDE.md` | Open Claude Code in that directory. Approve the project server when prompted. |
| Claude Desktop | `claude-desktop.example.json` and a guide | Choose **Add server** when you want the wizard to update the Desktop configuration, then fully quit and restart Claude Desktop. |

The Desktop installer checks the existing `forma_closet` entry. It leaves conflicting entries untouched. When editing an existing configuration it makes a uniquely named backup. The example contains one `mcpServers` entry. Merge only that entry if configuring it manually. To remove it later, remove only `forma_closet` from the client's MCP configuration and restart the client. A project-scoped connection is available in that project. You can always refuse requests immediately in the plugin with `/formacloset off`.

## Try a conversation

> Use Forma Closet to pick three outfits for an evening at a jazz club. Keep my boots and necklace. I like lace and dark red. Check available garment photos if I enabled them. Explain which details you verified and send the choices to the Stylist tab.

> Keep the jacket from B. Find something less formal for the legs. Show me two alternatives.

> Try on the second choice temporarily. Leave it for me to inspect.

> Revert your preview.

Locks are enforced for all pieces a package may affect. Add a specific garment to the **Wardrobe** draft to make it mandatory in every assistant suggestion. **Avoid** filters case-insensitive text fragments in the metadata and personal tags. Use exclusions for a precise block. If an excluded piece is in your draft, remove it before asking for suggestions. Your chat can only judge visual details it has received. Check the final fit yourself.

## One chat for character and clothing

Open `/forma closet` to manage the wardrobe permission. Open `/formacloset setup` to prepare the **2.9** Closet assistant workspace. No second workspace is required for combined requests. Regenerate older workspaces to include the new tool fields.

| Request | What to enable |
| --- | --- |
| “Show me three evening outfits with my locked shoes.” | Enable stylist. The assistant can assemble and configure proposals. |
| “Try B with the other jacket and the black ribbon.” | Enable temporary try-ons. Ask it to read options, apply a version and group values, then inspect the preview. |
| “Use my saved Evening shape with B.” | Allow wardrobe IPC in Forma and share saved shapes in Closet. Also allow try-ons to see a linked preview. |
| “Look at B from the side and back.” | In Forma, enable character views, body access and automatic camera angles. In Closet, share character views. Leave both windows open and wait for redraw. |
| “Make the previous face edit a little softer.” | End any linked try-on. Enable editing in Forma and character design in Closet. The assistant reads controls and applies a reversible layer edit. |

A linked preset pauses the current draft. It never writes the preset back into Customize+. Closet's **Save** records a specific preset revision. Only a confirmed **Keep** changes the active Penumbra collection, Glamourer equipment and Forma's wear choice. Undo requires the same actor and collection, the expected shape revision and the necessary plugins. After an interrupted operation check both plugins before continuing.

## Priority suggestions

Run `/formacloset setup` again after updating the plugin. Reopen the generated project in Codex or Claude. Enable the stylist and **Allow priority suggestions** for the current connection. **Allow temporary try-ons** is a separate choice. No assistant permission enables a permanent Keep, a global default edit, a change to protection or normalization.

> Inspect the body and feet in the second outfit. Explain any competing mods, try a different base if the vanilla item shows, and suggest an order. Leave the proposal in Closet for me to review.

With `access.priorities`, call `closet_inspect` using the active board and choice. Each entry under `priorities.mods` covers one mod and its slots. The report shares the range, current and planned values of the proposed clothing, conflict flags and anonymous overlap evidence. `visibleFrom` may name a participating slot, return `external`, or be unavailable. Check the per-item `presence` after redraw. The report omits external mod identities, directories, collections and raw Penumbra settings.

Use `closet_configure` with a change such as `{"slot":"body","priority":"front"}` only when `canSuggest` is true. Supported choices are `auto`, `front`, `back` and `default`. The last removes the suggested outfit override. Specify a mod only once, even when it supplies several slots. Exact and fixed priorities, slot locks and protection remain under player control. For `base_visible`, inspect the item variants and toggles. A tie or a higher number alone cannot confirm which option is enabled.

A change to the assistant's active try-on counts against the live correction budget. An outfit with explicit priority rules requires priority permission for remote preview. Revoking the grant ends a remote try-on that carries explicit rules. Changing a rule yourself takes over the try-on. Disconnecting resets the permission. Previously saved outfits and local history keep their rules.

## Access and boundaries

- Access starts disabled. **Enable stylist** allows other processes running as your Windows user to query the local interface. The pipe accepts one client at a time. This is a local account boundary. It does not authenticate a particular chat provider.
- The model can see eligible names, makers, tags, fit hints, slot assignments, favorites, visible saved outfit names and notes, style preferences, draft and relevant current clothing. It uses short-lived item IDs. Folder paths, Penumbra collections and raw character profiles are outside the tool schema. Names and notes may themselves contain personal information.
- **Share garment photos** allows the chat to see approximate thumbnail colors and request up to six matching, generated clothing thumbnails per call. Results can be processed by the chat provider. The tool does not expose a path argument, game screenshot, cover art or arbitrary file reader. Revoking permission stops future requests. It cannot retract results already delivered.
- **Allow temporary try-ons** enables preview and revert for an assistant proposal. The assistant cannot interrupt a manual preview. Revoking this permission or disconnecting asks Forma Closet to restore an active assistant preview. Closing the main window also ends a manual try-on. Character changes, unload or 30 minutes without calls end the assistant session.
- The plugin validates the session, current wardrobe revision, slot, package, fit and locks. It refuses to use a stale board or changed actor. A preview request acknowledges a request for redraw. The game is the place to verify the final result. Only the player can use **Keep**.

- **Share saved shapes** exposes full preset names, opaque IDs and revisions. History remains private. **Share character views** sends permitted game crops to the client on request. Each image may include nearby players, the environment or UI. Automatic views move and restore the camera. Manual pins in Studio are separate and have no retrieval tool.
- **Allow character design** shares Forma's authorized controls, preferences, current layer information and temporary editing access. These rights require the matching permissions inside Forma. Disable them in either plugin to stop new combined requests. Close the Forma session to end its separate connection.
- Style memory stores votes and successful Keep counts locally. When enabled it contributes a preference hint for eligible pieces. You can pause learning or clear the recorded data in Settings.

## MCP tools

| Tool | Purpose |
| --- | --- |
| `closet_status` | Read session, revision, eligible counts, locks, worn pieces, draft, permissions and the current chat's proposals. Check which card is selected and which is actually being previewed. |
| `closet_search` | Search by words, shelf, technical slot, newest, favorites, sets or a specific item's set. With photos enabled, use `color` for a color family or `similar` with a known garment ID. Use offset to page through up to 40 results at a time. |
| `closet_photos` | Request eligible thumbnails by item ID with photo permission. |
| `closet_saved` | Read compatible Forma Closet saves, ten per page. The private suggestion history is excluded. |
| `closet_ideas` | Set `count` from 1 to 15 (default 3). Generate combinations from sets, preferences, a seed and optional `occasion`, `aesthetic`, `anchor` or `slot`. |
| `closet_propose` | Post one to 15 distinct named outfits in one request with reasons. Include all draft items. Each outfit can carry a `shape`, `shapeRevision`, `fit` and `angle`. |
| `closet_preview` | Request a temporary preview for the current board and choice 1 through 15. |
| `closet_revert` | End the current assistant preview. |
| `closet_recall` | Show a saved look by its one-based position in `closet_saved`. Add the page offset to the position within the page. |
| `closet_options` | Read base versions, dye channels and 12 groups per page. Supply a board and choice to inspect overrides. |
| `closet_configure` | Replace, add or remove a slot. Set a version, groups, stains, palette, angle, shape revision, temporary fit or permitted relative priority. An active assistant try-on updates immediately. |
| `closet_palette` | List actual game stains and six coordinated palettes. Filter by name or hex. |
| `closet_inspect` | Review slot overlap, mod conflicts, body choices and observed equipment after redraw. Use `scan` once for a pose check on a settled assistant preview. Poll without it for results, corrections and `review`. |
| `closet_shapes` | List enabled whole-character presets from Forma, up to 40 per page. |
| `closet_view` | Receive one authorized JPEG crop. Scope defaults to body. Face and detail crops need matching Forma permissions. |
| `closet_designer` | Get Forma status or controls, request a temporary edit or undo the last unchanged assistant step. Use both sets of session and revision tokens. |

Start with `closet_status`. Use the session and revision in every other request. After a proposal, use the returned board and revision. Refresh status when a revision changes, a redraw finishes or a request times out. Verify the current state before retrying a change. The server has no tool for permanent commits or general commands. Version and toggle edits apply to a proposal or to the current assistant try-on. The player can take over by changing settings manually.

### Visual review

1. Check `closet_status` for current permissions. `closet_ideas` accepts occasions such as `evening` or `winter` and aesthetics such as `elegant` or `street`. Use `slot` for a single garment and `anchor` for a piece to build around.
2. Use `closet_propose` and ask for `closet_preview` only if authorized. Wait for the redraw and inspect the result. A look can carry an exact saved Forma revision plus temporary fit. With `access.outfitFit` enabled, send integer slider hundredths between −25 and 25 for `chest`, `waist`, `hips`, `thighs` or `tail`. Zero clears that offset.
3. Request `closet_inspect` with `scan` set to true, then poll without that flag. Treat unavailable scans and partial results as inconclusive. An equipment match cannot confirm that a garment looks right. Use `closet_view` for permitted game views of the active outfit. Available angle values include `current`, `front`, `frontleft`, `left`, `right` and `back`.
4. Read `review.view` from a new inspection. To make a visual correction, send it as `view` with a short `observation` and the proposed change to `closet_configure`. The token expires after two minutes or a change to the preview, revision or permissions. Request a fresh view after the redraw. Never reuse earlier images as evidence for a new revision.
5. Stop at the requested limit or when `review.remaining` reaches zero. The session budget also counts live edits without an observation. Switching boards does not refill it. The player can set the limit from zero to eight, reset it locally or revoke preview permission. Keep and saving remain local user actions.

**Example refinement.** Call `closet_options` first. If version 2 and choice 1 of group 3 are the requested combination, pass `changes` as `[{"slot":"body","version":2,"options":[{"group":3,"values":[1]}]}]` to `closet_configure` with the latest session, revision, board and choice. Use `version=0` for automatic and `automatic=true` in a group to restore its default handling. An empty values list only works for a multi-select group. A palette overrides individual dyes within the same request. Use `shape=none` to unlink a shape.

For character edits get `closet_designer` controls first. Copy `editor.session` and `editor.revision` into `editorSession` and `editorRevision`. Use the existing wardrobe `session` and `revision` as well. A preview request contains an `edit` object with a title and authorized sliders or bones. Check editor status after a change. Avoid repeating a timed-out edit. Wait at least two seconds between camera requests.

With photo sharing enabled, `previewColors` shows estimates by family. If `readingColors` is true the index may still be incomplete. Use the color filter for shortlisting, then request the actual thumbnails. Color coverage is approximate and can include trim or shadows. Dyed equipment can look different in game.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| The chat cannot see Forma Closet | Open the exact generated project and start a fresh chat. Check project trust and MCP approval. Re-run setup after a client or PowerShell update if its path changed. |
| Status says unavailable | Open `/formacloset setup` in game, enable the stylist again and leave the window open. Only one instance may listen. |
| Wardrobe has fewer pieces than Mod Closet 2 | Some packages affect other systems or have no compatible slot. Check hidden shelves, body tags and exclusions. Use **More tools** for detailed inspection. |
| A previous look has skipped pieces | Review the displayed subset. Resolve missing mods, locks or unsupported combinations before using it. |
| Try on is unavailable | Check Penumbra and Glamourer, the active character, loading, combat, duties, GPose and competing temporary settings. End other try-ons, wait for the redraw and refresh status. |
| A garment has no photo | Matching generated thumbnails are optional. Check photo settings or request suggestions from names and tags. A cover visible in game does not automatically qualify for sharing. |
| You only want local suggestions | Leave the connection off. Choose **Stylist → Mix outfits** and use keywords such as lace or boots. |

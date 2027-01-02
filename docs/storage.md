# Storage

The Storage mod adds the **Storehouse**: an Edo-period A-frame granary roofed in riveted metal plates (`Storage/Structures/storehouse.glb`, 5.2 m tall and about 7.5 m long, no interior) with a large general
inventory, storage filters, a hauler job for up to three people and a hauling network over every storage and machine in its outpost.

## Storehouse

- Record `1-Storage.mod`, made in the data phase from the imported look `900000-Storage.mod` plus its own functionality `3-Storage.mod`
  (General storage `2950-gamedata.base` copied with `function` 2, resource storage): a 16 × 12 grid of any item type, stacks ×10, 40 building materials, build category `STORAGE` with no `building group` (so it never folds into a group of the look it was copied from), `max operators` 0 (the
  panel's Workers line reads "-"; General storage's own is 5). It is unlocked from the start: every start research adds it to its `enable buildings` (`_Default Start` and each research a start lists, since a start with research of its own never gets `_Default Start`; `StorehouseRecords.StartResearch`). As a fallback for a start that finishes no research, research **Storehouse** (`2-Storage.mod`: tech level 1, 1 hour, no cost or requirements, grouped with the research that unlocks a General storage, else Buildings) unlocks it too.
- As a resource storage (function 2, not General storage's 13) it is one the game's own searches use both ways: a machine's workers fetch an
  empty input's item from it (`ProductionSystem.NearestSource` takes only function 2 storages), by its Take priority, and the game's haulers
  and workers put things in by its filters and Put priority (`IStorageFilter`, `IStoragePriority`), with no network link needed.
- It can only be built outside: a ghost standing in or on another building is refused ("A storehouse must be built outside.").
- Its reach is its outpost: the circle of the player town it belongs to (125 m when new, growing to fit its buildings) plus 30 m, so
  buildings on the edge count; a storehouse in no outpost reaches 150 m round itself (`NetworkScan.Reach`). Storages, machines and loose
  items outside it are left alone, so haulers never walk to a nearby town.

## Manage storehouse

Clicking the storehouse opens its inventory as any storage's. Its building panel adds one button, **Manage storehouse**, which opens the window
with three tabs, and a **Haulers** bar (n/3) under Condition. The panel clips lines past its lower edge and other mods add lines too, so the
mod adds no other button: Assign selected is on the Hauling network tab and the right-click menu's Work as. The **Manage storehouse** key (N by default, rebound on the
settings' Controls page) opens or closes the selected storehouse's window as well (while its panel is up), and **Esc** closes it. The window reads the system's published views and changes the world only through
commands, so it never races the simulation.

**Size:** the engine draws text at the screen's size (and never under its least size) while the window's boxes are pixels, so the window
measures its text each frame and grows by as much as the text is wider than its design (1340 by 680 at 1080 lines), never smaller than that
nor past the screen; the Rename and Production hold windows grow the same way.
The **−** and **+** buttons left of × shrink or grow it by 10% (text with it), from 50% up to 300% or until it fills the screen, whichever comes
first; the size is the setting **Storehouse window size (%)** (default 100), kept between games (`WindowZoom`).

Setting **Inventory reach (m)** (100 to 500, default 100) is how far a selected character may stand and still open the inventory with a click,
once the engine supports it (Engine support).

## Storage filters

The item categories as the F10 item menu groups them (Items, Weapons, Crossbows, Armour, Containers, Limb replacements, Maps), each with its
sub-categories (an item's function, a weapon's skill, an armour's slot, a limb's slot). Each item is Forbidden or allowed at a tier: Low,
Deferred, Normal, Preferred, Important, High, Critical (the engine's `StoragePriority`).

- An item's own setting wins over its sub-category's, which wins over its category's; nothing set is Normal. Setting a category clears the
  settings under it; Reset returns to inheriting.
- The storehouse's storage takes only allowed items (`IStorageFilter`), and the game's own haulers rank it by tier (`IStoragePriority`).
- The search box lists matching items from every category.
- The storage's own **Put priority** and **Take priority** (the game's, which the panel shows for every storage) are set here, from Forbidden to
  Critical, through the game's `SetStoragePriority`. The engine still shows them on the panel too (no engine hook hides them yet).

## Hauling network

Every finished storage and machine of the player's within range, rescanned on load, when the window opens, every 60 ticks and with Rescan,
shown on the flow grid (below). Any other building with an inventory and no production (a shop counter, a mod's chest) counts as a storage:
it takes what the player could put in by hand, and haulers fill it only while it is on the grid, never with leftovers (its goods may be for
sale). Only the storehouse is in the network at first; a node joins when it is dropped on the grid, when a link names
it, or when its Pick up box is ticked.

- A link leaves from one card of its source (its own or a copy) and moves what the source holds now and the target takes now. A card's links
  run in their order (↑ in the card's details moves one earlier), the first with room first. The details box lists every link (a long target name
  takes two lines, the whole name on hover) and scrolls when they do not fit.
- **Grid order:** haulers work the grid like a page, top row first, left to right, then the next row down, one step per card that sends
  something or whose node picks up loose items (its own card, linked or not), and after the last start again at the top (`HaulingNetwork.SendingOrder`, `Cursor`: the card last served, set when a hauler picks
  up). So to share a storage's goods between places in turn (A, B, C...), copy its card and link each copy to a different place: each copy is a
  step of its own. The toolbar's **Order** toggle chooses how trips start: **whole grid in turn** (default) goes on from the card after the
  one last served, so every card has had a turn before any comes up again; **top left first** starts every trip at the first card, so the
  first card with something to carry always goes first (`FlowOrder`).
- Links ignore the game's hauling rules: they pull from any storage, and a machine or deposit (a well, a mine, a farm) also takes its own
  product back into its output slot, up to its capacity. A line of wells can pass water from well to well to a water tower.
- A link into the storehouse follows its filters.
- A node whose **Put priority** is Forbidden (the building panel's, or the storehouse's own in the Storage filters tab) gets nothing from the haulers: no link, gathering or leftover puts anything into it (`NodeView.PutForbidden`), as the game's own searches pass it over. With Problems on, a forbidden card that links or Pick up would fill is red.
- **Pick up** on a node (a box under its card's port and in its details; a ticked card has a red line along its bottom) has the haulers
  bring it loose items it takes that lie within **Loose item reach** of it (setting, 100 m by default). Only the storehouse's is ticked at first; ticking one outside the network puts it in.

### Compatible storages

A node sends what it holds (a storage limited to some items: only those; a machine: its output; a crafting bench, a mod's included: everything it can craft, so it can be wired before it has made any) and takes what its limits allow (the
storehouse: anything; a storage: its listed items or its item type; a machine: its inputs and its own output; a crafting bench: what its
input sections draw for the front craft, less any leftovers of another item there). Two nodes are compatible when
some item is in both: general storage → iron plate storage is offered, iron plate storage → greenfruit storage is not.

### Flow grid

The network as cards on a grid 10 columns wide and at least 12 rows tall, growing a row whenever a card reaches the bottom row (always one empty row under the lowest card, up to 100 rows; the grid scrolls), with a wire per link in any direction (out of the source's right side, into the target's left), its
order at the start. Drag a card to move it (onto another card: they swap), drag from a card's ▸ port onto another card to link them, and drag
a node from the tray onto a cell to add it. Each wire starts at the card it leaves, labelled with that card's step in the grid order (2), with
its place among the card's links after a dot when the card sends down several (2.1, 2.2), and ends at the target's closest card. Clicking a
card shows its node's name (wrapped onto a second line when long), what it holds, its step ("Step 17 of 23"), the links it sends each with its wire's number ("17.1 → Soap Shelf"), Pick up, Add a copy and Take out of the network; with no card picked the box lists
the haulers and what each is doing. A label cut to fit anywhere in the window shows its whole text as a tooltip. The toolbar has **Help** (how the grid works, over the grid until closed), Rescan, the haulers' count and
Assign selected.

**Search:** the box over the tray takes plain text (any part, ignoring case) and matches a node by its name, what it holds, or the items it names as
sending or taking (a machine's inputs and output, a storage's listed items; one open to any item matches only by name or what it holds,
`GridSearch`). The tray lists only the nodes it matches, and the grid greys out every card it does not (a picked card stays lit).

**Highlights:** two toggles at the foot of the details box (under Take out of the network) colour the cards. **Unlinked** shades every card with no wire in or out grey-violet. **Problems** shades a card red when links bring it things but it has no room for any of what their sources hold now (full), amber when it sends down links and holds things, but none its targets take (nothing to send; holding nothing at the moment, as a machine between batches, is no problem), and grey-violet when it has no wire and Pick up is off (`GridProblems`). A picked card with a problem says which under the toggles.

**Add a copy** puts another card of the picked node (its second line reads Copy 1, Copy 2...) in the free cell nearest its own, up to 8
copies; **Remove copy** takes the picked copy off with the links it sends (later copies' links move down with their cards). A copy is the same
node: links into any of its cards are links to it, and each wire into it ends at its closest card, so several farms spread over the grid can
each link to a copy of one wheatstraw storage beside them. A link from a copy leaves that copy and is a step of its own in the grid order.

## Haulers

The Storehouse hauler job (task type 5100) is offered at the storehouse; at most three people hold it per storehouse (the fourth is refused
with a bark). Shift and a right-click on the storehouse also give it, in place of the game's Hauling to job there. A hauler first puts
away what it still carries for the job (what a target had no room for): into the storehouse while its filters allow it and it has room, else into the network's node
nearest the hauler that takes it, else into the nearest storage or machine in range that does, else onto the ground at the storehouse, so it never stays loaded. At the end of each round of the grid (its next link trip goes back to a card at or before the one last served, or the grid has nothing to carry; with **top left first**, only the latter) it then flushes its own inventory as the game's Ditch resources would (`Haulers.Ditchable`, `HaulPlanner.EndsRound`): goods and resources (item function 0), raw food (15) and all its food but the first, each into the storehouse while its filters allow them and it has room, else the network's nearest node that does; what nothing takes stays carried, and weapons, armour, kits and whatever it wears (a belt lantern) always stay. Then it takes the best trip:

1. Steps: the first card in the grid order (from the one after the card last served, or from the top left with **top left first**)
   that has something to carry; within a card, what goes into the storehouse at the higher filter tier first. A card whose goods were
   gone when the hauler got there has still had its turn. A Pick up node's own card, when its links carry nothing now, brings it the
   loose item nearest the hauler that it takes. A card linked to several targets fills them in link order, starting at the target after the
   one its last delivery went to (the card's turn), so a source with too little for all of them feeds each in turn (A, B, C, A...). A trip
   whose goods were gone does not move the turn.
2. Otherwise gathering: allowed machine outputs no link takes, into the storehouse; and (setting **Haulers gather loose items**, on by default)
   loose items within Loose item reach with no owner or the player's, to each node in the network whose **Pick up** box is ticked and that takes them (the
   storehouse only what its filters allow). Highest tier first (the storehouse's filter tier, Normal for any other node), then the item nearest
   the hauler, then the node nearest the item.

A trip carries at most 20 units and what the hauler has room for. Storage items move as they are (quality and wear kept); a machine output is
made into items as the game's haulers make it. A hauler who finds fewer units than planned delivers them in the trip's target order and skips
the targets left with none.

A hauler is at a building's stop as the game's own workers are: within 40 of its position or its footprint's edge, twice that once it has
stopped (`SiteReach`); at a spot on the ground within 3 m. A walk that ends short of its stop is tried again twice, then the errand is called
off (`Haulers.Retries`).

## Network inventory

Every item stack in range by category and sub-category, each line naming its container. The search box has a brighter fill, the tabs' hue. Hovering or clicking a line shows its container and
distance; right-clicking sends the lead selected character there and opens the container on arrival (Engine support). The search takes plain
text (any part, ignoring case) or, with Regex ticked, a regular expression, over item names or container names.

## Building names

Every building the player built and owns gets a `Rename` button on its panel (`RenameWindow`). It opens a RENAME box (at most 40 characters)
holding the building's name; RENAME or Enter sends the engine's `RenameSite`, Cancel, Esc or a click outside changes nothing. The name, trimmed,
replaces the building's own on its panel, inventory titles and the job list (`Hauling to: <name>`); an empty one gives the building's own back.
The engine keeps it in the save (`meitou custom name`) and shows it without the mod; Meitou 0.27.0 dropped its own button for it; a game whose engine has its Rename button back (`Meitou.Game.Building.RenameBuildingDialog`) shows that one and the mod adds none.

## Production holds

Every machine of the player's that makes an item (a production machine's or farm's output; not a storage) gets a
`Pause at` bar under Condition (the stock filling toward X, value stock/X or Off, "(paused)" while it waits) and a `Resume at` bar (Y against X)
(`HoldWindow`). Where the engine's bars take clicks (`UiBuildingRow.Press` / `Step`, found by reflection: `BarControls`), a click on a bar opens
the window and its - / + buttons step the amount by 1 (Shift 10; below 0 is Off, Resume at stays below Pause at); on an older Meitou a
`Production hold` button opens it. The window takes **Pause at** X and **Resume at** Y (blank: off; Y must be below X); SET or Enter sends `SetHoldCommand`,
Cancel, Esc or a click outside changes nothing.

- **Crafting benches** take a hold only on a Meitou without crafting bills (0.53.0, found by the type `Meitou.Simulation.Production.CraftBill`):
  with them a bench's bills pause and resume its crafts, and the bench shows no bars. A bench's hold from an older game is dropped at the first
  count after loading, which releases its paused crafts.
- **Stock** (`HoldStock`, every 30 ticks): in a player outpost, every complete, standing building of the machine's owner there: storage grids,
  outputs and benches' finished items (inputs and bags in grids left out). Outside every outpost, the machine and the owner's storages within
  the game's source range.
- **Rule** (`HoldRule`): a free item pauses at stock >= X; a paused one resumes at stock <= Y, or without Y below X.
- **Pausing** needs the engine's `Meitou.Simulation.Production.IProductionHold` (`ProductionHook`): found by name, implemented by a type
  emitted at load (only `Holds`, so it adds no tick step) and added as the `hold hook` system. The engine asks it whether production of an
  item at a site is paused. A held machine makes nothing and its operator goes on to the next job; a bench
  works its first queued craft that is not held; a held farm harvests but waits to replant. On a Meitou without the hook the holds are kept and
  shown, and the button says it needs a newer Meitou.
- **Save:** the mod's `holds` save data (`HoldSystem`, version 1): each held machine's site, amounts and paused items.

## Multiplayer

Needs Meitou 0.28.0 (`apiVersion` 9). Only the server runs the mod's systems; a joined player's machine has the windows only.

- Played factions (`Played.Faction`): the host's and every joined player's. Each finished storehouse of any of them is scanned, hauls and
  takes the Storehouse hauler job; its range holds only its own faction's buildings and loose items no one owns or its faction owns.
  Production holds work on any played faction's machines and count each machine's own outpost stock.
- Commands (`Multiplayer/CommandTypes`, `RegisterCommand`, known as `storage:<name>`): `set-filter`, `rescan`, `set-node-active`,
  `set-pick-up`, `set-flow-order`, `place-node`, `copy-node`, `link`, `assign-haulers`, `go-to-storage`, `set-hold`. The server takes one from a
  joined player only when the sender's faction owns the storehouse or machine; `assign-haulers` (the sender's selection, at most 256) and
  `go-to-storage` also need every character named to be of the sender's faction.
- Windows' view (`Multiplayer/SnapshotSource`, snapshot extra `storage:view`, `SnapshotCodec`): every storehouse view (filters, network,
  nodes, inventory, haulers, Put and Take priority), the production holds and the What's new state, published with each snapshot. Every
  machine's windows, the server's too, read it from the frame's snapshot (`StorageFeed`). A node's room for each item its network holds is
  counted when the server first writes a view (scans every 2 s). Names and haulers' lines are in the server's language.

## Panel order

On a Meitou with `UiBuildingAction.Priority` (set by reflection, `PanelOrder`), Manage storehouse shows above other mods' building panel buttons
(priority 10), Production hold in load order (0) and Rename below the building's own mods' buttons (-10). Without it the buttons keep load order.

## What's new

Once a game is ready (loaded or new), the shared What's new window (GutenStructure docs/whats-new.md, compiled in from
`build/gutenstructure/msbuild/WhatsNew`) lists what changed in each release since the version the player last saw. The X in its top right, a
click outside it or Esc closes it, and the version is then kept as seen in the hidden setting `SeenVersion` (`meitou.user.json`). With none
kept, it shows only when the loaded save has the mod's data (`StorageMod.PlayedBefore`), listing the newest 5 releases; a player new to the
mod gets no window and the version is kept at once. The list is `Storage/changes.json` (newest first, entries `{"version", "lines"}`). Each
version bump that changes what players get adds an entry at the top; engine-update adds a "Works with Meitou X.Y.Z" entry itself.

## Engine support

`Storage/Ui/StorageWindows.cs` looks up `ModInterface.OpenStorage(site, walker, reach)` and `UiRegistration.AddStorageReach(record, reach)`
by reflection. Without them (Meitou 0.24.0) a click opens the inventory at the game's own reach and Go there gives a move order only.

## Save

Each storehouse's filters, its network's cursor, nodes (in or out, grid cell, copies' cells and Pick up) and links (with the card each leaves)
are saved in the mod's save data (`StorageSave`, version 7, with the network's order, each card's turn and what each hauler carries for the job, by its lasting id; version 4 reads as whole
grid in turn). Versions before 4 read with each link on its source's own card and their split and turn
dropped; version 2 with Pick up on the storehouse only, and version 1 with no copies.

## Languages

The mod's text is in every language Kenshi ships (GutenStructure docs/translations.md): `Storage/Locale/<code>.json` holds one catalogue per
language, embedded in the assembly. `ModText.Register` gives it to the engine for the settings and other engine-drawn texts; other texts go
through `ModText.Get`/`Format` where the mod makes them. A new or changed text needs its line in all nine catalogues (the shared tests check).


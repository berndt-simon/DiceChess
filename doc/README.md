# Dice Chess

Chess with generic chips. Each turn the player:

1. **Picks** one of their chips with a click, which also **rolls** a weighted die whose faces
   are the six chess classes. Hovering first shows what each face would do.
2. **Moves** the chip as that class, using normal chess movement and captures, for this one
   move only.

If the rolled class has **no legal move**, the chip is **destroyed** and the turn ends (the
classic rule; the menu's "No move?" can instead lose the turn or roll again). There
is no king, check or checkmate. A side loses when all its chips are gone. The match is a draw
after 100 plies (50 turns each) without a capture or a destroyed chip.

## Classic rules (as agreed)

| Face   | Weight | Chance |
|--------|-------:|-------:|
| Pawn   | 8 | 50 %   |
| Knight | 2 | 12.5 % |
| Bishop | 2 | 12.5 % |
| Rook   | 2 | 12.5 % |
| Queen  | 1 | 6.25 % |
| King   | 1 | 6.25 % |

- A pawn roll moves the chip toward the enemy. It moves one square, or two squares from the
  owner's back two ranks when both squares are empty. It captures diagonally. There is no en
  passant and no promotion.
- No castling.
- **Endgame bias (kept on purpose for now):** a chip on the enemy's back rank has no pawn
  move, so selecting it is a 50 % death sentence. The bot accounts for this risk. See
  "Variants" for how to change it.

## Running

```
.\run.cmd                                   # build, open the menu
.\run.cmd --mode bot                        # straight into a game vs the bot
.\run.cmd -Capture captures\f.png -CaptureAfter 8 --mode botvbot --seed 3
.\run.cmd --showcase --mode hotseat         # all six class models on the board
.\run.cmd --board Marble                    # start on the marble board
.\run.cmd --mode host --nick Ada            # LAN: host straight away (also join, watch, find)
.\run.cmd -NoBuild --mode join --nick Grace --address 127.0.0.1 --autoplay   # a bot plays the seat
.\run.cmd -- --help                         # every dev option (parsed by ConsoleAppFramework)
dotnet test --project tests\DiceChess.Core.Tests
```

`run.cmd` finds the newest Godot 4.8 .NET console build under `C:\prj\GodotSdk`. Set
`DICECHESS_GODOT` or pass `-Godot <exe>` to use a different one.

Controls: left-click a chip to roll for it, then a destination. Forfeit is in the Esc menu. Right-drag orbits the camera, the wheel zooms, R resets the view,
F11 toggles exclusive fullscreen, and Esc opens the menu.

The board comes in walnut and maple or in marble (white Carrara squares, bluish-grey Bardiglio
squares, Emperador frame), picked in the menu. Both are procedural shaders in `game/shaders`:
each tile samples its own part of the pattern, seeded from its position, and noise octaves
finer than a pixel fade out so nothing shimmers when the camera moves. Anti-aliasing defaults
to MSAA 4x plus SMAA, with no temporal AA.

The project targets .NET 11 (`global.json` pins SDK 11.0.101) with runtime async switched on
(`Directory.Build.targets`), on Godot 4.8 whose own packages target .NET 10.

## Bot strength

Pick the strength in the menu, or pass `--level Easy|Medium|Hard` together with `--mode`.

| Level | Plays |
|---|---|
| Easy | A random chip and a random legal move. |
| Medium | Looks one round ahead: its own turn plus the opponent's expected best reply. Every chip, die face and move is searched exactly. |
| Hard | Looks two rounds ahead: own turn, reply, own turn, reply. Its first turn is exact, but it re-scores only the 4 chips that Medium ranks highest, and per die face only the 3 moves that Medium ranks highest. Deeper turns narrow to 3 chips per side and 2 moves per face, captures first. Takes about 0.5 s per chip choice in the midgame. |

Bots search on a background thread, so the board keeps animating while they think.

## Replays

Every match writes a replay automatically to
`%APPDATA%\Godot\app_userdata\Dice Chess\replays\<date>-<time>-<seed>.dcr`. The file is
rewritten after every decision, so a crash or a quit still leaves a usable replay.

A replay holds the match's dice seed and every decision taken, as plain text with one line
each: `select e2`, `roll`, `move e2 e4`. Die faces are not stored. The n-th roll of a match
always comes from the same seeded `DiceStream`. In LAN games the host sends the seed to the
client, so both machines write the same file.

```
.\run.cmd --replay C:\path\to\file.dcr --speed 3
```

The first line, `dicechess-replay <revision>`, says which rules the decisions were played under.
A game plays every revision from `Replay.OldestReadable` to `Replay.Revision` and refuses the
rest with a message naming the game version that recorded the file. Bump `Replay.Revision`
whenever the same decisions could play out differently (movement, die weights, `DiceStream`,
the stuck-chip rule) or the layout changes; raise `OldestReadable` only when older files can no
longer be replayed faithfully.

## LAN play

Set **Your name** in the menu (it starts as the machine name and is remembered). One player
picks **Host LAN game** and plays White. Others pick **Find LAN games**: hosts announce
themselves by UDP broadcast on port 24681 once a second, and the list shows each one as
"Ada is waiting" (**Join** or **Watch**) or "Ada vs Grace" (**Watch** only). An address can
also be typed. Play runs over UDP port 24680 (ENet); allow both ports through the firewall.

Spectators (up to 63) can join at any time. They receive the seed and every command so far,
rebuild the board without animation, then follow live. Their camera slowly orbits the board:
a flick of right-drag spins it on at that speed, a still release stops it (this works in every
mode). Only the seated player's requests are accepted; spectators cannot move.

When a player leaves mid-match, whether by quitting, closing the window, or returning to the menu,
the other player and the spectators see a forfeit. After a match both players can press
**Play again**; the host starts the rematch once both have. Spectators get no such button.

The host is authoritative. It validates every command and rolls every die, then broadcasts
the accepted commands. The client only sends requests. Both sides run the same deterministic
`Match`, so only the command stream crosses the wire, as three integers per command.

Both players need the same game version. On connecting, the client sends its version and the
host turns away any other, so two builds with different rules never share a match. The version
is shown at the bottom of the menu.

## Versions and builds

The version comes from git tags via MinVer. Tags are set by hand with a `v` prefix: `v0.2.0`
builds as exactly `0.2.0`. Later commits build as `0.2.1-preview.0.<commits since the tag>`.
Without any tag every build is `0.0.0-preview.0.<height>`.

`.github/workflows/build.yml` runs on pushes to `main`/`master`, on `v*` tags and on pull
requests. It builds and tests the solution, then exports Windows x64 with Godot 4.8 (editor and
export templates are downloaded once and cached). The artifact `DiceChess-<version>-windows`
holds one self-contained `DiceChess.exe`; the .NET assemblies are embedded
(`dotnet/embed_build_outputs`). CI writes `major.minor.patch.0` into
`application/config/version`, which the exe's file and product version fall back to.

Local export, with the Windows templates installed in Godot's export templates folder:

```powershell
& <godot console exe> --headless --path . --export-release "Windows Desktop" build/windows/DiceChess.exe
```

Folders Godot must not import (`src/DiceChess.Core`, `src/DiceChess.Analyzers`, `tests`, `tools`,
`doc`) carry an empty `.gdignore`. The `.uid` files Godot writes next to the game scripts are
committed, as Godot 4.4+ requires.

## Layout

| Path | What |
|---|---|
| `src/DiceChess.Core` | Rules engine. Engine-free and unit-tested: board, movement, die, `Match`, the expectimax bot, and lathe geometry for the piece models. |
| `src/DiceChess.Game` | Godot layer: 3D board and animations (`View/`), HUD, `MatchDirector` (routes commands between players, bot, network and engine), and `Net/` (ENet session). |
| `src/DiceChess.Analyzers` | A single diagnostic suppressor. It silences RS0030 only in Godot's generated entry-point glue, which writes to `Console.Error`. |
| `tests/DiceChess.Core.Tests` | xunit v3 tests for the rules, the bot and the mesh winding. |

## Variants

Everything that varies by play style lives on `RuleSet`:

- `Die`: any `WeightedDie` (for example a flat 1/6 die).
- Movement per class: pass a different `IMovementRule` for any `PieceKind`. For example, a
  pawn rule that reverses at the far wall removes the endgame bias described above.
- `StuckRule`: `Destroy` (classic), `ForfeitTurn`, or `Reroll`. All three are implemented
  and tested, and the bot handles all three. They are the presets `Classic`, `Forfeit` and
  `Reroll`, picked in the menu ("No move?"); replays and LAN hosts send the preset's name.
- `QuietPlyLimit` and `StartingLayout`.

A variant that needs per-chip state (for example a "bounced" pawn direction) would add that
state to `Chip`.

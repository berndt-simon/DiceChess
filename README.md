# Dice Chess

Chess with generic chips and a die that decides how they move.

![Hovering a chip shows what each face of the die would do for it: on b1 only a Knight roll can move, so it is an 88 % risk](doc/screenshots/hover.jpg)

Every chip starts on a chess square, but none of them is a particular piece. On your turn you
click one of your chips and the die rolls for it. The die's faces are the chess classes, weighted
like an army: Pawn 50 %, Knight, Bishop and Rook 12.5 % each, Queen and King 6.25 %. The chip
moves once as the rolled class, with normal chess movement and captures. Hover a chip first to
see what each face would do for it, and how likely it is to roll a class with no move at all.

There is no king, no check and no checkmate: wipe out every enemy chip to win.

| Marble board, a King roll with its moves | Forfeit, and the table goes flying |
|---|---|
| ![A King roll on the marble board, its destinations marked and an enemy chip under threat](doc/screenshots/marble.jpg) | ![The board tipped up, chips flung into the air](doc/screenshots/flip.jpg) |

## Download

Get the latest `DiceChess-<version>-windows-x64.zip` from
[Releases](../../releases), unzip, and run `DiceChess.exe`. It is a single self-contained
executable; nothing else needs installing.

## Playing

- **Against a bot:** Easy (random), Medium (looks one round ahead) or Hard (two rounds).
- **Two players, one screen:** the board turns to whoever moves.
- **Over the LAN:** host a game, or find the games open on your network and join or watch one.
  Spectators can join at any time and catch up instantly. Allow the game through the firewall
  (UDP ports 24680 and 24681).

  <img src="doc/screenshots/lobby.jpg" alt="The LAN game list: Ada is waiting, with Join and Watch" width="560">

- **No move?** Pick what happens when the rolled class cannot move the chip: it is destroyed
  (classic), the turn is lost, or the die rolls again.
- **Forfeit** from the Esc menu when it's hopeless. The table goes flying.
- Every match is saved as a replay under `%APPDATA%\Godot\app_userdata\Dice Chess\replays`.

Controls: left-click a chip to roll for it, then a marked square to move. Right-drag orbits the
camera (flick it to keep it turning), the wheel zooms, R resets the view, F11 toggles fullscreen
and Esc opens the menu.

## Building

Godot 4.8 .NET and the .NET 11 SDK. See [doc/README.md](doc/README.md) for the full rules,
development options, the LAN protocol, replays and how releases are built.

## License

[MIT](LICENSE)

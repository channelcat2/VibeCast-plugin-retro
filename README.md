# Retro games for VibeCast

A plugin for [VibeCast](https://github.com/channelcat2/VibeCast) that plays your Super Nintendo games from the couch.

Add it under **Settings > Plugins**, which also adds the [video filters](https://github.com/channelcat2/VibeCast-plugin-filters) it needs. Open **Retro games** on the home page and choose the folder with your games. It finds `.sfc`, `.smc` and `.zip` files, also in folders inside it. No games come with it.

## Browsing

Each game shows its box, a description, the year, the maker and how many can play. Rows put together what you played last, your favourites, games for three or more, and each genre. All games follow from A to Z. Page up and down jump to the next letter.

The boxes are fetched once, all of them bit by bit after the list was first opened, and kept in the size they are shown in. Those around the game in focus are always ready before they come into view.

The boxes and pictures come from [libretro-thumbnails](https://github.com/libretro-thumbnails/Nintendo_-_Super_Nintendo_Entertainment_System) on GitHub, which can be turned off. A picture beside a game, with the same name, comes first.

## Playing

| | Controller | Keyboard |
| --- | --- | --- |
| Cross | Cross or left stick | Arrows |
| B, A, Y, X | The button in the same place | Z, X, A, S |
| L, R | Shoulders | Q, W |
| Start, Select | Start, Back | Enter, Space |
| Menu | Hold Start and Select, or the Guide button | Esc |
| Fast forward | Right trigger | |

- **Saves**: Save and Load in the menu keep up to 8 moments of a game. It also saves by itself, so that it goes on where you left it. What the game itself saves is kept as well.
- **Controllers**: up to five. The page at the top shows how many there are and lets you bind each button and choose who is which player. The adapter for five players is plugged in when a third controller is there and the game knows it.
- **Filters**: every game starts on a Trinitron picture tube, and can have another filter. Plain shows its pixels as they are. “Try them while you play” goes through the filters and their presets while the game goes on.
- **Sound filters**: a television, an arcade cabinet, a tape and more. Off at first. “Match the picture” chooses the one that belongs to the picture filter.
- **Settings of a game**: shape, edges, volume, less delay, finer tilted ground, a faster console, less flicker, and what is plugged in. Games made for the mouse or the Super Scope get those by themselves.

## Working on it

Needs the .NET 10 SDK, and the folder of the video filters beside this one, built, for some of the tests.

```powershell
$env:RETRO_ROM = 'C:\some\homebrew.sfc'   # Without a game, the test of the emulator is skipped.
dotnet test tests
dotnet build src -c Release
```

- `core/build.sh` builds the emulator, `core/bsnes_libretro.dll`, from its source at a fixed version.
- `tools/facts.py` makes `src/data/snes.json.gz`, what is known about each game.
- For checks, `VIBECAST_RETRO_PADS=2` pretends two controllers and leaves real ones alone, and `VIBECAST_RETRO_QUIET=1` plays no sound.

`lib` holds the two libraries of VibeCast that it is built against. [How plugins work](https://github.com/channelcat2/VibeCast/blob/main/docs/plugins.md) says how to try a build in VibeCast, and how a version is published.

## Licence

GNU General Public License, version 3 or any later version. See [LICENSE](LICENSE).

- The emulator is [bsnes](https://github.com/libretro/bsnes-libretro) by byuu/Near and its contributors, in the version of libretro, GPL-3.0-or-later. The exact commit is in `core/build.sh`.
- `src/data/snes.json.gz` is under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Names, makers, years, genres and players are from [libretro-database](https://github.com/libretro/libretro-database). The descriptions are the shortened beginnings of articles on [Wikipedia](https://en.wikipedia.org), by its authors. Each game's page names its article.
- SDL (Zlib), SDL3-CS and Vortice.Windows (MIT).

Nintendo and Super Nintendo are trademarks of Nintendo, which has nothing to do with this.

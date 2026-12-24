# Retro games for VibeCast

A plugin for [VibeCast](https://github.com/channelcat2/VibeCast) that plays your old console games from the couch: NES, Super Nintendo, Game Boy, Game Boy Color, Game Boy Advance, Nintendo 64, Genesis, Master System, Game Gear, PlayStation, PlayStation 2, Dreamcast, GameCube, Wii, Xbox, Xbox 360, PlayStation 3, Wii U and arcade machines. It plays games for DOS and for the first Macintosh computers too.

![A cartridge on its way into the console](https://channelcat2.github.io/VibeCast/pictures/room.webp)

**[How to use it](https://channelcat2.github.io/VibeCast/retro-games.html)** · [Get VibeCast](https://channelcat2.github.io/VibeCast/)

Add it under **Settings > Plugins**, which also adds the [video filters](https://github.com/channelcat2/VibeCast-plugin-filters) it needs. Open **Retro games** on the home page and choose the folder with your games. It looks in the folders inside it as well, and knows the console by the file. No games come with it.

| Console | Files, also inside `.zip` | Emulator |
| --- | --- | --- |
| NES | `.nes` `.unf` `.unif` | Mesen |
| Super Nintendo | `.sfc` `.smc` | bsnes |
| Game Boy, Color, Advance | `.gb` `.gbc` `.gba` | mGBA |
| Nintendo 64 | `.z64` `.n64` `.v64` | Mupen64Plus with GLideN64 |
| Genesis (Mega Drive) | `.md` `.gen` `.smd` `.bin` | BlastEm |
| Master System, Game Gear | `.sms` `.gg` | Gearsystem |
| PlayStation | `.cue` with its `.bin`, `.chd`, `.pbp`, `.m3u`, also inside `.zip` and `.7z` | PCSX ReARMed |
| PlayStation 2 | `.iso` `.chd` `.cso` `.zso` `.cue` `.m3u`, not inside `.zip` | LRPS2, made from PCSX2 |
| Dreamcast | `.chd` `.cdi`, `.gdi` or `.cue` with its tracks, `.m3u`, not inside `.zip` | Flycast |
| GameCube | `.iso` `.gcm` `.rvz` `.gcz` `.ciso` `.dol` `.m3u`, not inside `.zip` | Dolphin |
| Wii | `.wbfs` `.rvz` `.iso` `.wia` `.ciso` `.gcz` `.wad` `.dol` `.m3u`, not inside `.zip` | Dolphin |
| Xbox | `.iso` `.xiso`, not inside `.zip` | xemu |
| Xbox 360 | `.iso`, `.zar`, a folder with `default.xex` in it, or a download as the console keeps it, whose name is about 40 letters and digits. Not inside `.zip` | Xenia Edge |
| PlayStation 3 | `.iso`, or a folder with `PS3_DISC.SFB` or `PARAM.SFO` in it, not inside `.zip` | RPCS3 |
| Wii U | `.wua` `.wux` `.wud` `.rpx` `.wuhb`, or a folder with `title.tmd` or `code`, `content` and `meta` in it, not inside `.zip` | Cemu |
| Arcade | A `.zip` for each game, as MAME names them, such as `pacman.zip` | MAME |
| DOS PC | A folder for each game, or a `.zip` or `.dosz` for each. Copies of CDs, as `.iso` or `.cue`. Myst for Windows is here too | DOSBox Pure, ScummVM for Myst |
| Macintosh | Disk images: `.dsk` `.img` `.image` `.dc42` `.hfv` `.hda` `.toast` `.cdr` `.iso`, and StuffIt `.sit` | Mini vMac |

Games of the PlayStation can stay in their `.zip` and `.7z` files. Which of the two it is, its first bytes tell, not its name. They are listed without being unpacked. The first start of a game unpacks it, with a screen that says how far it is, and from then on it starts at once. Unpacked discs may take 20 GB, or what you choose under **Storage for unpacked discs**: those not played for the longest time go first. Several discs can be in one archive or in one each. Saves go by the game, so they are the same for a packed and an unpacked copy.

The PlayStation 2 needs a file from the console itself: the program it starts with, often called its BIOS, 4 MB large. It belongs to Sony, so it does not come with this. Put the one from your console into the folder with the games, under any name. Without it, a game says that this file is missing. The PlayStation can use the program it starts with, which a few games want: put the file, 512 KB large, into the folder with the games, under any name, and not in an archive. Then its games also start with the console's own intro, except when you continue from a save. The settings turn that off for all games, and the settings of a game for that one. An American or European file is best: with only a Japanese one, just Japanese games get the intro, since it refuses the others.

The Xbox needs two, which belong to Microsoft. One is the starting program in its chip, 512 bytes large, mostly called `mcpx_1.0.bin`. The other is its BIOS, 256 KB or 1 MB large, in the changed version that emulators need, mostly called `Complex_4627.bin`. Put both into the folder with the games. The first is known by what is in it. The second is found by its name, which has to have “Complex”, “4627” or “Xbox” in it and end with `.bin`.

The PlayStation 3 needs its system software, a file called `PS3UPDAT.PUP`, which Sony gives away. The first time you start one of its games, VibeCast offers to download it from Sony, about 200 MB. You can also put the file into the folder with the games yourself. The first start of the console unpacks it, and the first start of each game makes all of it ready for your computer, which can take many minutes. A copy of a disc that is still locked needs its key beside it, with the same name and ending with `.dkey` or `.key`. When you copy such a game to the VibeCast server, its key goes with it.

The Wii U needs no file from the console, but a copy of a whole disc (`.wud` or `.wux`) is locked with a key of its own. Put that key beside the game, with the same name and ending with `.key`, or into a file called `keys.txt` in the folder with the games. A `.wua` file and a folder with `code`, `content` and `meta` need none. While a game is new, it can stutter for a moment when something is seen for the first time.

The Dreamcast needs no file from the console. Games save on a memory card of their own, one for each game.

### Arcade games

Files of arcade games are known by their names, so keep names like `mslug.zip` as they are. About 7,600 versions of games are known, by the list of MAME, version 0.289. A set from another version mostly works, and a game says so when files are missing in it.

- **Boards**: many games need the files of the board they ran on, such as `neogeo.zip` for Metal Slug. Put them beside the games. They don't show up as games, and a game says which one it lacks.
- **Disks**: a few games, such as Killer Instinct, had a hard disk or a CD inside. That is a `.chd` file, in a folder with the name of the game: `kinst.zip` beside `kinst/kinst.chd`.
- **Coins**: Select (Back, View or Create) puts one in, then Start begins. It costs nothing.
- **Buttons**: 1, 2, 3 and 4 are the lower, right, left and upper button, 5 and 6 the shoulders. The triggers are gas and brake. Trackballs, wheels and guns are moved with the left stick.

What an `.iso` is for is read from the disc, not from its name. The PlayStation 2, the GameCube and the Wii need a graphics card that knows Direct3D 11, the Xbox and the Wii U one that knows OpenGL 4.5, the Xbox 360 one that knows Direct3D 12, the PlayStation 3 one that knows Vulkan, and all of them a fast processor.

A game on several discs is one game in the list, when the files are named “… (Disc 1)”, “… (Disc 2)” or an `.m3u` names them. **Change disc** is in the menu while you play. An emulator that can't go on with a game ends only that game, and says so.

### Games for DOS

Each game is a folder with all its files, or a `.zip` file of that folder, in the folder with your games. The name of the folder is the name in the list, such as `Doom (1993)`: the year chooses how fast the PC is. Nothing else is needed. VibeCast finds the program that starts the game. When the game comes with a text that asks for the sound card first, as many collections have, VibeCast answers it with the best one. **Sound card**, in the menu of a game, chooses another. The MT-32 needs `MT32_CONTROL.ROM` and `MT32_PCM.ROM` in the folder with your games, and the Sound Canvas uses the instruments of Windows (`src/Instruments.cs`). If it takes the wrong one, choose another under **Startup program** in the settings of the game. A game on CD works when its discs lie in the folder as `.cue`, `.iso` or `.chd` files: the first one is put in, and another one is chosen under **Change disc** in the menu of the game. When a game asks for the sound card before it starts, VibeCast answers Sound Blaster. To be asked, choose that program under **Startup program**. What a game writes, such as its own saves, is kept apart, so your files stay as they are. A game that has to be installed from floppy disks or a CD first is best installed on another PC or in DOSBox, and its folder copied.

A game on CDs can also be the copies of its discs, as `.iso` or `.cue` files. All discs of a game lie in one folder and are one game in the list. VibeCast copies the game's folder from the first disc to drive C the first time, as its installer would have done, and puts every disc in a drive of its own, so you don't change discs. This works when a disc holds a game that can run, such as Red Alert. One that is still packed in its installer isn't listed.

- **Keyboard and mouse** go to the game, as on a PC. Because games use Esc themselves, hold Esc for the menu of VibeCast.
- **Controller**: for many known games the emulator chooses fitting keys itself. In others the cross is the arrow keys, Start is Enter, Back is Esc, and the four buttons are Ctrl, Alt, Shift and Space. **Controller**, in the settings of a game, makes the left stick the mouse instead, or a gamepad or joystick of that time.
- **Mouse with a controller**: the right stick moves the mouse, slowly with a small push. The right trigger clicks, and the left trigger right-clicks. If a known game uses the triggers for something else, the shoulder buttons click instead, and if it uses the right stick, that stays as it is. **Right stick**, in the settings of a game, always makes it the mouse, or gives it back to the keyboard.
- **Remote**: the arrows and OK are the arrow keys and Enter, Play/Pause is Space, Page up is Esc and Page down is Ctrl. That is enough for calm games and menus.
- **On-screen keyboard**, in the menu, types with a controller, a remote or the mouse. The left stick pressed in brings it too. **Start other program**, also there, shows all programs of the game, such as its SETUP.
- Quit the game in the game itself, and you are back in VibeCast. Leave it by the menu, and you continue from the same moment next time.

The programs in a folder tell which game it is, by the list of libretro. Else its name does. See `src/Dos.cs`.

#### Myst

Myst was made for Windows, but needs none: ScummVM plays it from the files of the game. Copy the folder of the installed game, or everything on its CD, into the folder with your games. The first edition for Windows, Myst: Masterpiece Edition and the 25th anniversary edition work, realMyst does not. It stands among the games for DOS.

- **Controller**: the left stick or the cross moves the pointer, more slowly while the left shoulder button is held. The bottom button clicks, the right one skips a film, the left one drops a page, the top one shows the map of the Masterpiece Edition, and Start opens the options of the game.
- **Remote**: the arrows move the pointer, OK clicks, Play/Pause holds and lets go, Page up skips a film and Page down opens the options.
- When you go on later, you begin at the book of the age you were in, as in the game itself.

See `src/Myst.cs`.

### Games for the Macintosh

Each game is an image of its disk: `.dsk`, `.img`, `.image`, `.dc42`, `.hfv`, `.hda`, `.toast`, `.cdr` or `.iso`, on its own or in a `.zip` file. What is in it tells that it is for a Macintosh, not its name. Several disks of a game are one game in the list, when their files are named “… Disk 1” and “… Disk 2”. Files packed for the Mac work as they are too: StuffIt archives (`.sit`), also inside `.bin` or `.hqx`, and compressed disk images. They are unpacked the first time.

A game that comes only as an installer is installed by itself the first time, in a Mac you don't see. A few games ask for the name and the serial number from their box when they first start. Type them with a keyboard. They are kept with your saves of the game. When a game brings a newer Sound Manager than the startup disk has, it goes onto a copy of that disk. Before System 7.1 it also needs QuickTime, which is taken from any other Mac disk in your games folder.

Two things belong to Apple, so they do not come with VibeCast. Put both into the folder with the games, under any name:

- **The ROM of a Mac.** The one of a Macintosh Plus, 128 KB large, plays the games in black and white. The one of a Macintosh II, 256 KB large, plays those in colour. With both, each game gets the one that fits its year, and **Mac model**, in the settings of a game, chooses the other.
- **An image of a startup disk**, such as System 6 or System 7. It goes into the Mac before every game that has no system on its own disk. One on the VibeCast server serves every PC: it is downloaded with the first game that needs it. The system must already be installed on the disk, so its installer disks will not do. With several, **Startup disk** chooses one for a game.

When one of them is missing, the game says so. Otherwise the game opens by itself, without the startup of the Mac and its desktop, and when you quit the game you are back in VibeCast. **Startup program**, in the settings of a game, chooses another program on its disks, or **Mac desktop**, where you open the disk and then the game yourself, as it was back then. A disk with many programs shows the desktop by itself. Save with **Save** in the menu, and next time you continue from that moment. An update of the emulated Mac makes a new start of such saved places, so save in the game too where it can. What is written on a disk is kept apart, so your files stay as they are.

- **CPU speed**, in the settings of a game, is chosen by the year of the game, which can stand in the name of its file, such as “Game (1995).dsk”. Music and 3D games of the nineties need the faster Macs of their time.
- **Keyboard and mouse** go to the Mac. Alt is its Option key. Hold Esc for the menu of VibeCast.
- **Controller**: the sticks move the mouse, the left one quickly and the right one slowly, and B, the lower button, or the right trigger clicks. Y holds the mouse button until you press it again, for the menus of the Mac. A is the space bar, X is Tab, Start is Return, Back is Esc, and the cross is the arrow keys.
- **Remote**: the arrows move the mouse and OK clicks. Play/Pause holds the mouse button until you press it again. **Remote arrows**, in the settings of a game, makes them the arrow keys instead.
- **Type text**, in the menu, sends words to the Mac without a keyboard. When you leave a game, VibeCast quits it on the Mac too, so that it can write down what you reached.
- **CPU speed**, in the settings of a game, makes it faster than it was.

Most early games for the Mac were shareware and never came in a box. The best known of them have a cover that was made for VibeCast from the screens of the game, and says so at the bottom. A picture with the same name beside the game takes its place.

See `src/Mac.cs`, and `core/mac` for how Mini vMac became a library. `tools/facts_mac.py` makes the list of known games. `tools/mac_covers.py` makes the covers, from the pictures in `tools/mac-screens`.

## Browsing

Each game shows its box, a description, the year, the maker and how many can play. Rows put together what you played last, your favourites, games for three or more, and each genre. All games follow from A to Z. With games for several consoles there is a row for each, and the button at the top shows only one of them. Page up and down jump to the next letter.

The boxes are fetched once, all of them bit by bit after the list was first opened, and kept in the size they are shown in. Those around the game in focus are always ready before they come into view.

The boxes and pictures come from [libretro-thumbnails](https://github.com/libretro-thumbnails) on GitHub, which can be turned off. Where that has none, as for many prototypes, the front of the box comes from the [LaunchBox Games Database](https://gamesdb.launchbox-app.com). One that does not come is asked for again after a while. A picture beside a game, with the same name, comes first.

In the game room each cartridge has its real label and each disc its real print. They are cut out of the scans of the [LaunchBox Games Database](https://gamesdb.launchbox-app.com), and fetched for the games you come to. `tools/media.py` makes the lists that say which scan belongs to which game, and `src/Room/Stickers.cs` cuts them out. A game without a scan gets the middle of its box instead, and on the Master System its title on the red strip. The same setting turns them off.

The boxes are built like the real ones: a black plastic case with a hinge and a hang tab for the Genesis, cardboard with flaps for the Super Nintendo, a jewel case with a clear lid for the PlayStation, and so on. Paper under film and glossy card shine as you turn them. Tops, bottoms and sides that nobody has scanned are made to match the front. `src/Room/Boxmaker.cs` makes them.

The boxes on the shelves wear the scans of the real ones too, with their spines on the sides, as far as somebody scanned them. Until a scan is here, and without one, a box has the cover of the list and a spine that is painted. A picture beside the game goes before all of them. `src/Room/Pictures.cs` keeps each front, spine and label as the graphics card reads it in the folder `room`, about 400 KB for a game, and gets those of the other games ahead of time, slowly.

All of these pictures go through `src/ArtShelf.cs`. It looks on this PC first, in the folder `art` with the pictures as they came, then on the [VibeCast server](https://channelcat2.github.io/VibeCast/server.html), and only then on the internet. What had to come from there is brought to the server, so that no other PC fetches it again. Copying a game to the server brings its box with all sides and its label along, and those of games that lie there already are added bit by bit while nothing plays. Manuals go the same way, one at a time and with long pauses, since they are large. The Internet Archive is asked only for those that the server lacks. Whoever may not add games to the server only gets pictures from it. An older server without pictures or manuals changes nothing.

### Boxes and manuals

The box, the manual and the cartridge (or disc, disk or game board) are on the page of a game. In the game room, the box is among the buttons at the bottom right: X or Square on a controller (the left one of the four), Play/Pause on a remote, F4 on a keyboard, or a click. The keys do the same in the list. In the room both are real things there: the box comes off the shelf into your hand, and the booklet and the cartridge or disc come out of it. While you play, **View manual** in the menu holds it in front of the television, and the game waits.

- Left and Right turn the box, the cartridge or the disc round, or turn a page. Up and Down tip them, and Up twice shows the contacts of a cartridge. Page up and down turn four leaves of a manual.
- In the game room, the box opens for its manual, which looks out of it as far as it has been loaded, and then comes out into your hands. It goes back in the same way.
- In the game room, the right trigger, fast forward on a remote, Tab or a click with the middle mouse button opens the box, and closes it again. What is in there is seen, and the manual and the cartridge or disc can be taken out of the open box. Turning the box closes it.
- OK zooms in and out. From near by, the arrows look around on a box, and Down alone reads a manual from its first page to its last.
- With a floppy disk in the hand, the same button slides its metal shutter open and holds it there, so that the disk itself is seen through the window. Letting go snaps it shut.
- Play/Pause (X or Square on a controller, F4 on a keyboard) takes the cartridge or disc out of the box, and Menu the manual. While one of them is out, the button of the other swaps them. Back puts them back in, and then the box on its shelf. With a mouse, click the sides to turn, click the middle to go closer, and right-click to go back. Turning the wheel down takes out the cartridge or disc, up the manual.
- A side that nobody scanned is made from what is known about the game. A game without a known manual says so. **One of your own** goes beside the game, as a PDF file with the same name, or into the folder of the game.

The sides of the boxes come from the LaunchBox Games Database, and the manuals from the [Internet Archive](https://archive.org). A cardboard box also has its real top, bottom and both narrow sides where somebody scanned them: of nearly all American Super Nintendo games in the [scans of Near](https://archive.org/details/near-snes-scans-jpg) at the Internet Archive, of some games of the other Nintendo consoles there, and single edges in the LaunchBox Games Database. The archive's scans are of unfolded boxes, so `src/data/sides` says where in the scan each side is. `tools/unfold.py` finds the folds, `tools/over.py` tells left sides from right ones, and `tools/sides.py` writes the lists. What nobody scanned is painted to match. The archive is asked for one thing at a time (`src/Archive.cs`), first for what somebody waits for, then for manuals, and for the boxes of a whole library last. No scan is in this plugin: each is fetched when it is needed, a manual when somebody opens it, and kept, up to 1 GB of manuals, and 4 GB of boxes and all other pictures. As soon as a manual opens, all its pages are made ready (`Booklet.Ahead`), because drawing a sharp one can take half a second. The setting for boxes and pictures turns this off too. `src/data/boxes` and `src/data/manuals` only say which scan belongs to which game, made by `tools/boxes.py` and `tools/manuals.py`. `src/Holding.cs` is what the buttons do, `src/Room/Hand.cs` how it looks in the room, `src/BoxScreen.cs` the page outside of it, and `src/Booklet.cs` cuts scans of open booklets into pages.

### The game room

While something takes a moment, such as looking through the games, fetching one from the server or starting a later console, a screen says what is being done and how far it is. The room is made ready a few seconds after VibeCast has started, so that it opens at once.

The games are shown as a list or in the game room. The room is what one sees at first. The list is one of the themes too, the first of them, before the looks of the room. The right trigger on a controller, Fast forward on a remote, Tab on a keyboard, or **Theme** in the menu of a game and at the top of the list opens a strip with a picture of each (`Themes.cs`). Left and Right choose, the room behind it goes along, OK takes it and Back cancels. At the list, `ListPage.cs` paints that over the room, with the same games in the same places. In the room a bookcase shows the cover of every game, and each console has its own part of it. The room is furnished for the years of the console: a den of the 80s for the NES and the Master System, a bedroom of the early 90s for the SNES, the Genesis, the Game Boy and the Game Gear, a late evening in the 90s for the Nintendo 64, the PlayStation and the Game Boy Color, and the first years of the 2000s for the Game Boy Advance, the PlayStation 2, the GameCube, the Xbox, the Xbox 360 and the PlayStation 3. The bookcase is never more than a few shelves long, however many games there are. The game you are at floats out to you, with its cartridge beside it. Next to the television stand the games you played lately and your favourites, which have a golden star. A game without a picture gets a cover with a pixel creature of its own. Play, and the box goes to the table, the cartridge comes out, somebody blows on it if it was not played for a month, and it goes into its console the way it really does: under the flap of an NES, into the top of a Genesis or a Nintendo 64, into the back of a Game Boy. A PlayStation and a GameCube open their lids for the disc, a PlayStation 2, an Xbox and an Xbox 360 slide out their trays, a PlayStation 3 draws it in through its slot, and nobody blows on those. The television warms up and the camera moves in until the game fills the screen. A handheld shows its game on its own small screen. Some consoles bring the screen they belong to, in every look of the room: an arcade game is played on a cabinet that stands on the floor in place of the desk, with the sign of the game lit above it and a coin that goes in first, a DOS game on a PC with its monitor, and a Macintosh game on the Mac itself. When you leave the game, everything goes back to its place, quickly. “Reset” in the menu takes you to the console, with its reset button about to be pressed, or the switch of a handheld or another console without one. OK presses it, and Back leaves it alone.

- OK while it is on its way makes it go faster, Back turns around.
- LT, F5 or Rewind opens the bar below from anywhere on the shelf, and once more goes to the next console. The right stick to the side, the skip buttons of a remote or Ctrl with Left or Right go to the next console at once. Each console begins at the game they were at last.
- Up from the top shelf leads there too: a bar with all consoles, each with a photograph of its model in the room (`src/Room/icons`), the games played lately and the favourites, and below them the letters of the console. The shelf goes along with the choice. The bar begins at the consoles, with the letters one press below. A console they have not been to begins at its middle letter, so that both ends are as near. Down or OK stays there, Back returns to the game one came from. See `Browse.cs`.
- The room has ten looks. **Through the years** is the one described above. The others are places of their own, with their own light, movement, background sound, desk, television, seat and shelf: **Sunset drive**, **Midnight arcade**, **Orbit**, **Under the sea**, **Neon rain**, **Inside the machine**, **Dragon's keep**, **Pixel land** and **Haunted night**. **Settings > Theme** has them too. A new one is a `Skin` in `src/Room/Skins.<Name>.cs` with a shader in `src/Room/shaders/skins/<Name>.hlsl`: add it to `Skins.All`, to the list of shaders in the project file, give it a sound in `Quiet.cs`, and a picture of 512x288 in `src/Room/themes`, taken with invented games. In seven of them a game has no board to stand on but a place of its own, such as a bubble or a niche: its `Showcase`, in `Sets.Places.cs`, says how much room a game takes and makes what is around it for the size of its box. The shelf is laid out for that (`Shelf`), so it is made anew when the look changes. Its furniture is in `Sets.Near.cs` and `Sets.Far.cs`, and its `Rack` says whether its shelf is a straight one that stands still while the camera goes along it, or a tower that turns on its place while the camera and the room stay still. Nothing else about a shelf moves, and neither does the room. A jump to another console, letter or section is as short as one over a few parts of the shelf: `World.Leap` leaves out what lies between, and `World.Went` says how far the camera has really gone. `ROOM_SKIN=keep RoomShots.exe <folder> 1920x1080 snes:0::1:time=20` draws one 20 seconds in.
- The characters of a party walk about in the room (`World.People.cs`), one's own too. Without anybody else in a party nobody is there (`RoomScreen.Together`). They follow what happens and nothing waits for them, and the camera doesn't know about them. Seats come from `Kit.Ready`, so a new console needs nothing; a new look says with `Era.Footing` where the ground is and what they stand and sit on. `ROOM_PEOPLE="fox:1,cat:2" RoomShots.exe <folder> 1280x720 snes:0` draws them, and `snes:0:film=2,+3,1,go,3,back,2` a film.
- Behind a menu the room holds still, so that the graphics card has time for the menu (`Scene.Under`).
- While a game comes from the server or takes long to start, the television shows `Tape`: a small picture that is drawn on the graphics card and goes through the filter as a game does. `Scene.Tell` puts it on, `World.Swap` goes over to the console. `RoomShots` draws it with `snes:9:tape=0.45,4,1,0,0`. `VIBECAST_RETRO_SLOW=70` fetches from a server with 70 KB a second, to see it with a small game.
- Everything in the room is made by the code in `src/Room`: the furniture, the posters, the consoles, the light and the sounds. Nothing was recorded or taken from elsewhere, except for the covers, the labels and the prints of the discs.
- A console with a screen of its own says so in its `Kit`: `Brings` takes the television away, `Stands` puts it on the floor and takes the desk and all that is on it away too, and `Pays` is where the camera looks while a coin goes in. `Models.OnDesk` finds what belongs to a desk by its place. `Prop.Desk` says it for things where that is wrong.
- The consoles and controllers have the measures and the shapes of the real ones, compared with photographs. What is rounded is a formula first: `Clay.cs` joins and cuts shapes and lays a skin around them. All controllers are in `Grips.cs`. When a console gets new materials, they go last in the list in `Mesh.cs`.
- Along the shelves, every step is a small soft note, and the notes are a tune that a game of that console has: Korobeiniki for Tetris, the Moonlight Sonata for Resident Evil. Each visit to a console begins another one, chosen at random. All of them are old enough to belong to everybody, for music that was written for a game belongs to somebody. They are in `Tunes.cs`, with the game of each, and a new console needs a line there.
- All else that is heard is worked out from what things are made of and how they touch: a cardboard flap, the snap of a jewel case, contacts taking hold of a cartridge, the lid, the tray or the slot of a drive, a disc getting up to speed, the coil of the television. Every sound has three takes, comes from the side where the thing is, and has the echo of a small room. In the background there is what one hears through the window, very quietly: birds in the afternoon, crickets on a summer night. **Settings > Sound > Game room sounds** turns off the background, or everything. `Noises.cs` has the sounds, `Ears.cs` knows when they come, `Foley.cs` plays them, and `Voice` in `Noises.cs` says which ones belong to a console. On headphones `Phones.cs` plays them instead, so that they come from in front of the face and not from inside the head: each one goes along with the thing that makes it (`Heard.At`), straight to both ears and by way of the walls (`Hall`, one for each look of the room), through a head that `HeadModel.cs` works out. `Output.cs` asks Windows whether there are headphones, and **Settings > Sound > Spatial audio for headphones** says it for a DAC, which can't know. For checks, `VIBECAST_RETRO_PHONES=1` or `0` decides it together with `VIBECAST_RETRO_QUIET=1`. `tools/RoomSounds` writes them into files, one by one or as a whole visit, for loudspeakers or for headphones.
- It draws fewer points on a slow graphics card, and rests when nobody has pressed anything for a while.

## Playing

| | Controller | Keyboard |
| --- | --- | --- |
| Cross | Cross or left stick | Arrows |
| B, A, Y, X | The button in the same place. On a Genesis A, B and C are the left, lower and right one | Z, X, A, S |
| L, R | Shoulders | Q, W |
| Nintendo 64 | Left stick is the stick, right stick the four C buttons. A is the lower button, B the left one, Z the left trigger, L the left shoulder, R the right shoulder and the right trigger. The right and the upper button are C down and C up as well | Arrows are the stick |
| PlayStation, PlayStation 2 | Each button in its place, with both sticks in games that know them | |
| Dreamcast | Each button in its place, L and R are the triggers | |
| Arcade | 1, 2, 3 and 4 are the lower, right, left and upper button, 5 and 6 the shoulders, the triggers gas and brake. Select is a coin | |
| GameCube | A is the lower button, B the left one, X the right one, Y the upper one, Z the right shoulder, right stick the C stick | |
| Wii | With a Nunchuk: A is the lower button, B the right trigger, Z and C the left trigger and the left shoulder, 2 the right button, 1 the left stick pressed in, Home the right stick pressed in, + and − are Start and Back. The left button shakes the Wii Remote, the upper one the Nunchuk. Held sideways: 2 is the lower button, 1 the left one, A the right one, B the upper one, and a shoulder or trigger shakes it | The mouse is the pointer |
| Xbox | Each button in its place. White is the left shoulder, Black the right one | |
| Xbox 360 | Each button in its place | |
| PlayStation 3 | Each button in its place | |
| Wii U | Each button in its place. The first controller is the GamePad, the others are Pro Controllers | |
| Start, Select | Start, Back | Enter, Space |
| Menu | Hold Back (View, Create, Share or −), or Start and Select together, or the Home button | Esc |
| Fast forward | Hold the right stick in, or the right trigger, on consoles that have no button there themselves. The page of the controllers can give it any other button | |

A Wii Remote is played with an ordinary controller. Each game gets the one that suits it best by itself: the Wii Remote with a Nunchuk, alone, or held sideways, the Classic Controller, or the GameCube controller. **Controller**, under Game settings in the menu, changes that while you play. The right stick moves the pointer, and the mouse does too. For games that are played by swinging or tilting, **Right stick** in the same menu makes it swing or tilt the Wii Remote, and holding the right shoulder changes to the other use for a moment.

- **Saves**: Save and Load in the menu keep up to 20 moments of a game. It also saves by itself, so that it goes on where you left it. What the game itself saves is kept as well, as a `.srm` file that other emulators read. The Xbox 360, the PlayStation 3 and the Wii U can't keep moments, so there only the saves of the games themselves count.
- **Play together**: in a party on a VibeCast server, the others see and hear the game you open and play along from their homes. You choose who is which controller, and whoever has none looks on. It works with every console. Everybody is small in the lower corners as their character, who holds the controller of the console and presses what they press. The console itself stands beside whoever runs the game. When somebody takes over, it is thrown over to them, and when the next game is for another console, the new one takes the place of the old. **Show players**, in the menu, turns that off for your screen.
- **Take over**: in a streamed game, whoever's turn it is can choose **Take over** in the menu. The game then moves to their PC and runs there, so that their buttons no longer have to travel, and everybody else, the host too, gets the stream from them. **Give back** returns it. The host can take it back at any time, or turn off **Let players take over** under **Game** in the party's popup. The game keeps running while that is prepared, and stands still only for a moment when it moves. Saves stay with the host. When the connection to that PC is lost, the host goes on from where the game was a few seconds before. Whoever doesn't have the game gets a temporary copy, as with netplay, but never a console's system files. It works for the same consoles as netplay and needs the same version of the emulator. How it works is in `src/Far/TakeOver.cs`. The console that goes over is `src/Far/Gear.cs`, made from the models of the game room by `src/Room/Showpiece.cs`, so a new console needs nothing more, except perhaps a line in `View` for the side it is seen from. `tools\Icons <folder> beside` makes pictures of all of them.
- **Netplay**: the host of a party chooses whether games are streamed, as they are by default, or whether everybody's PC runs the game and only the buttons are sent, as in RetroArch. The picture is then as sharp as at home. The choice is under **Play together** in the menu of a game, in the settings, and in the menu **More** on the page of the party. Whoever doesn't have the game gets the game itself while they watch the stream, and changes over by itself once it is there. It comes from the VibeCast server if it has the game, and otherwise from the host, also when the server can't deliver it. A copy from the host goes only to people in the party, is not among their own games, and is removed when the game or the party ends. It needs the same version of the emulator on each PC. Whoever has another one, or a PC that is too slow, gets the stream, and the menu says why. The host decides what counts, and whoever joins begins in the middle of the game with the host's state; their own saves are left alone. It works for the NES, Super Nintendo, Genesis, Master System, Game Gear, Game Boy, Game Boy Advance, Nintendo 64 and PlayStation; the later consoles are always streamed, as is a game with a mouse or a Super Scope. How it works is in `src/Far/Netplay.cs`.
- **The host's games**: while you are in somebody's party, the list and the game room show what the host has. When they open a game, you see in your game room how it goes into its console, and how it comes back out when they are done. Choosing one puts it into the queue of the party. The host is asked with each game whether to play it now or to add it to the queue (`HostGames.Offer`). **Show my games**, in the menu of a game, brings yours back, and so does leaving the party.
- **Saves on a VibeCast server**: connected to one, your saves are the same on every VibeCast you use. You can also share a save under a name, and play those that others share. Each one remembers who played it and when. Shared saves are kept apart from your own, and when two people play the same one at the same time, both results are kept.
- **Controllers**: up to five. **Assign buttons**, in the menu of a game under Controllers, and **Controllers** at the top of the list are one page. It shows the real controller of each console, whose buttons light up and whose sticks move with yours, and beside it a list of its buttons. Press OK on one, or click it on the drawing, and then the button you want on your controller. Assign all buttons asks for one after the other. It goes for all consoles or for one, and the same page chooses who is which player and which button opens the menu in a game. The first game after opening VibeCast says which one it is, unless that is turned off in the settings. The adapter for five players is plugged in when a third controller is there and the game knows it.
- **Filters**: games for the television start on a vivid picture tube, those for a handheld on its small screen, and each can have another filter. In a game, “Use this filter for” gives it to that game, to all games of its console, or to all consoles with the same kind of screen: picture tubes, handhelds or computers. A game’s own choice comes first, then that of its console. Plain shows its pixels as they are. “Try them while you play” goes through the filters and their presets while the game goes on.
- **Sound**: one menu for the filter and the mode. The filters are a television, an arcade cabinet, a tape and more. Off at first. “Match picture filter” chooses the one that belongs to the picture filter.
  The modes, Game, Cinema, Big hall and others, fill surround speakers with the stereo or mono sound of a game. Off at first. They add about 12 ms of delay, or 16 with some consoles.
- **Screen layout**: the Wii U has a second screen, in its GamePad. The settings of a game show the TV, the GamePad, or both. While you play, Back (View, Create or −) and the right stick pressed in together switch to the GamePad and back. When the GamePad is seen, press the right stick in to touch its screen: the stick moves a pointer and A touches. Press it again to give the stick back to the game. A mouse touches too.
- **Game settings**: shape, volume and less delay, and what its console has besides: edges, which are hidden as a television hid them, finer tilted ground, a faster console, less flicker, the colours of a handheld, how fine the figures of a Nintendo 64, PlayStation, PlayStation 2, Dreamcast, GameCube, Wii, Xbox, Xbox 360, PlayStation 3 or Wii U are drawn, and what is plugged in. Games made for the mouse or the Super Scope get those by themselves.

## Working on it

Needs the .NET 10 SDK, and the folder of the video filters beside this one, built, for some of the tests.

```powershell
$env:RETRO_ROMS = 'C:\some\homebrew'   # A folder with a game for each console. Without it, the emulators only run the tiny ones the tests make.
dotnet test tests
dotnet build src -c Release
```

- `core/build.sh` builds the emulators in `core` from their source, each at a fixed version. `core/build.sh mesen` builds one.
- `core/build-heavy.ps1` builds the emulators of the PlayStation 2, the GameCube with the Wii, the Wii U, the Xbox 360, DOS and the Macintosh, and `retro_player.exe`, with Visual Studio. All but the one for DOS, and those of the Xbox and the PlayStation 3, run in that program of their own (`core/player`, and `src/Apart.cs` on this side), since they want a whole process for themselves. Pictures, sound and buttons go through shared memory. `RETRO_PLAYER_LOG=1` writes down all that they say.
- Arcade games: `core/arcade.txt` lists the source files of MAME that are built in, and `tools/arcade.py` reads from the same files what is known about each game. The library is larger than a file may be on GitHub, so it lies in `core/mame_libretro.zip` and the build unpacks it.
- `core/build-xemu.sh` builds the emulator of the Xbox, inside the image that xemu is built in for Windows.
- `core/build-rpcs3.sh` builds the emulator of the PlayStation 3, with MSYS2.
- `src/Packed.cs` looks into archives, `src/Unpacked.cs` keeps what was unpacked. SharpCompress stays at 0.50: its version 1.0.0 starts from the beginning for every file of a `.7z`, which takes minutes for a disc with many tracks. `tools/archives.py` makes the archives for the tests.
- `tools/facts.py` makes the files in `src/data`, what is known about each game: `python tools/facts.py <libretro-database> <a folder to keep pages in> gba`.
- `tools/Icons` makes the pictures of the consoles for the bar above the shelves: it follows light through their models in a small studio. `dotnet run --project tools/Icons -c Release -- src/Room/icons 500 snes` makes one again after its model changed. A new console needs one too, a test checks it. `snes:0:bar=0,4` in RoomShots shows the bar.
- `tools/RoomShots` takes pictures of the room without a window: `RoomShots.exe <folder> 1920x1080 snes:1.8 gb:3.82:1` is the SNES 1.8 seconds after OK, and the Game Boy at the end of the zoom, which it also compares with the picture of the game. `snes:0:hand=2` holds the box with its back to the front, `snes:0:loose=2` the back of its cartridge, `snes:0:open=1` the open box, and `snes:0:book=3.5` its manual, the file in `ROOM_MANUAL`, while a leaf is turned. `RoomShots.exe <folder> 1920x1080 pages <folder with PDF files>` shows how manuals are cut into pages.
- `src/Room/Era.cs` has the rooms: their walls, their light and which consoles belong to them. It also works out how light goes from wall to wall, once for each room. `Dressing.cs` has the things in them.
- The bookcase in the room has 3 parts, or 5 on a very wide screen. In the middle of it the games slide along instead of the camera, only while neither end can be seen. See `_slid` in `World.cs`, and the test `TheBookcaseIsShortAndNobodySeesItMove`.
- `src/Room/Carts.cs` has the cartridges, in millimetres as measured in scans of real ones. `Cast.cs` makes them: hollows, ribs, screws, molded words, and the board in its opening. From afar the same ones have far fewer triangles. `Shells.cs` says which games came in a cartridge of another shape or color.
- `src/Room/Kits.*.cs` has the consoles. A new one is a `Kit`: its box, its cartridge or disc, the console, how the one goes into the other, and where its reset button or power switch is.
- `tools/Pace` measures how evenly games run, without VibeCast and without a window: `Pace <folder for results> <game> [more games] play="5 Start 0.2; 9 A 20"`. It says how long the pictures take, whether the sound would run dry, and for how many pictures of the television each new one stays. With `lag="X-1 A"` it says after how many pictures a press is seen, best from a saved place (`state=`). Mario Kart: Double Dash!! shows its pictures as soon as they are drawn (`dolphin_immediate_xfb`), which is two sooner. Before another game gets that too, `sums=1` with and without it has to show the same pictures. `Fit.Even` in `src/Library.cs` says which games of the Nintendo 64 are kept at an even pace, and `src/n64-shaders` lists the shaders of known games.
- For checks, `VIBECAST_RETRO_PADS=2` pretends two controllers and leaves real ones alone, and `VIBECAST_RETRO_QUIET=1` plays no sound.

`lib` holds the two libraries of VibeCast that it is built against. [How plugins work](https://channelcat2.github.io/VibeCast/make-a-plugin.html) says how to try a build in VibeCast, and how a version is published.

## Licence

GNU General Public License, version 3 or any later version. See [LICENSE](LICENSE).

- The emulators are used in the versions made for libretro. The exact commit of each, and all that is changed in it, is in `core/build.sh` and, for LRPS2, Dolphin, Xenia Edge and DOSBox Pure, `core/build-heavy.ps1` and `core/patches`, for xemu `core/build-xemu.sh`, for RPCS3 `core/build-rpcs3.sh`:
  - [bsnes](https://github.com/libretro/bsnes-libretro) by byuu/Near and its contributors, GPL-3.0-or-later.
  - [Mesen](https://github.com/libretro/Mesen) by Sour, GPL-3.0.
  - [BlastEm](https://github.com/libretro/blastem) by Michael Pavone, GPL-3.0.
  - [Gearsystem](https://github.com/drhelius/Gearsystem) by Ignacio Sanchez, GPL-3.0.
  - [Mupen64Plus-Next](https://github.com/libretro/mupen64plus-libretro-nx), with [GLideN64](https://github.com/gonetz/GLideN64) by Sergey Lipskiy, GPL-2.0-or-later, with one file under GPL-3.0.
  - [PCSX ReARMed](https://github.com/libretro/pcsx_rearmed) by notaz and the PCSX team, GPL-2.0-or-later.
  - [LRPS2](https://github.com/libretro/ps2), made from [PCSX2](https://pcsx2.net) by the PCSX2 team, GPL-3.0-or-later.
  - [Dolphin](https://github.com/libretro/dolphin) by the Dolphin Emulator project, GPL-2.0-or-later. `core/dolphin-emu` is from the same source.
  - [xemu](https://xemu.app) by the xemu project, made from QEMU, in the [version for libretro](https://github.com/WizzardSK/xemu-libretro) by WizzardSK, GPL-2.0.
  - [Xenia Edge](https://github.com/has207/xenia-edge) by has207, made from [Xenia](https://xenia.jp) by Ben Vanik and its contributors, in the [version for libretro](https://github.com/WizzardSK/xenia-libretro) by WizzardSK, BSD-3-Clause.
  - [RPCS3](https://rpcs3.net) by the RPCS3 team, in the [version for libretro](https://github.com/WizzardSK/rpcs3-libretro) by WizzardSK, GPL-2.0.
  - [Cemu](https://cemu.info) by Team Cemu, in the [version for libretro](https://github.com/WizzardSK/cemu-libretro) by WizzardSK, [MPL-2.0](https://mozilla.org/MPL/2.0/). The exact commit is in `core/build-heavy.ps1`, and what is changed in it in `core/patches/cemu.patch`.
  - [DOSBox Pure](https://codeberg.org/schelling/dosbox-pure) by Bernhard Schelling, made from [DOSBox](https://www.dosbox.com) by the DOSBox team, GPL-2.0-or-later.
  - [Mini vMac](https://www.gryphel.com/c/minivmac/) by Paul C. Pratt, made from vMac by Philip Cummins and others, version 36.04, GPL-2.0. `core/mac` has what makes it a library, under the same licence, and `core/build-heavy.ps1` its settings.
  - [ScummVM](https://www.scummvm.org) by the ScummVM team, with only its engine for Myst, GPL-3.0-or-later.
  - [mGBA](https://github.com/libretro/mgba) by Jeffrey Pfau, [MPL-2.0](https://mozilla.org/MPL/2.0/).
- `core/player/player.cpp`, the program that runs LRPS2, Dolphin, xemu, Xenia Edge, RPCS3, Cemu and Mini vMac, may also be used under version 2 of the GNU General Public License, which the last three want.
- The files in `src/data` are under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Names, makers, years, genres and players are from [libretro-database](https://github.com/libretro/libretro-database). The descriptions are the shortened beginnings of articles on [Wikipedia](https://en.wikipedia.org), by its authors. Each game's page names its article. For the Macintosh, makers, years and genres are from [Wikidata](https://www.wikidata.org) (CC0).
- SDL (Zlib), SDL3-CS and Vortice.Windows (MIT), and [SharpCompress](https://github.com/adamhathcock/sharpcompress) by Adam Hathcock (MIT), which reads the archives.
- How StuffIt archives are read, in `src/StuffIt.cs`, is known from [XADMaster](https://github.com/MacPaw/XADMaster) by Dag Ågren and MacPaw, LGPL-2.1-or-later.

The names of the consoles are trademarks of Nintendo, Sega, Sony, Microsoft and Apple, who have nothing to do with this.

# KillerShell Changelog

All notable changes to KillerShell are documented here.

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.8.3] - 2026-12-28

1.8.3 adds remote connections and a clipboard history, and brings the taskbar back after a full screen remote desktop or a screen capture.

### Security
- The command line's registry output no longer contains your Windows or Office product key or a saved password. It says that the value is there and hidden.
- A Word or Excel file made to cause trouble can no longer hold up the previews. The part that can't be read is left out, and the rest of the file shows.

### Fixed
- Moving a terminal tab to another window asks first when something runs in it, and names the program. The move ended it without a word. Enter picks Cancel, and an idle terminal moves as before.
- The questions before KillerShell quits or updates name what still runs in the terminals, and Enter keeps it running. Both ended those programs without a word.
- An icon on the taskbar goes in when you press it and shows that its app is starting until the window is there. A second click no longer opens the app twice, and a start that fails says so. The KillerShell menu and the desktop's icons do the same. Shift+click and "Open" on the icon's card still start another one at once.
- A screenshot or another copied picture can be pasted into a terminal with Ctrl+V, for example into Claude Code. KillerShell saves it as a temporary file and pastes the path. Nothing happened before. When the program runs on another computer over SSH, the status line says that it can't open the picture.
- When the PC is short of memory, a slow desktop and taskbar get two minutes to answer, where KillerShell closed them after ten seconds and started them again. Low memory alone never turns the taskbar off, and files on the move are not cut off when the taskbar freezes. `taskbar.log` says when and why it was started again.
- The taskbar no longer crashes while it closes, as it often did during an update or when you turned it off.
- With KillerShell installed both for you and for everyone, uninstalling one copy keeps what the other uses: your settings, and whether it starts with Windows. They were lost. When one copy replaces the other, KillerShell still starts with Windows too.
- An update of a copy installed for everyone goes through when Windows can't reach the server that lists withdrawn certificates, such as behind a strict firewall. It was refused.
- KillerShell's icon on the desktop stays when a silent install, such as one by WinGet or Chocolatey, updates KillerShell or replaces your own copy with one for everyone. It was deleted.
- The taskbar comes back when a full screen app, a remote desktop or a screenshot tool's capture closes, where on some PCs it stayed behind the desktop until you clicked. When anything else hides, moves or covers it, it puts itself right within a few seconds.
- With a KillerShell window already open, its icon and "New window" on its taskbar button open a new window with one tab, and a file, folder or terminal opened from Explorer comes up as a tab in the open window. All of them opened a second window with a copy of all your tabs.
- A tab you drag out of the window opens in a window of its own again when you let go over the KillerShell desktop, its taskbar or Settings. It stayed where it was. The same happens when another KillerShell window doesn't take the tab, and from a maximized window you can drop it on the taskbar.
- Windows Update in Settings asks for an administrator once, at the first install or when you turn updates for other Microsoft products on or off, and the prompt names KillerShell. It lasts until you close Settings. Every click brought up a new prompt for Windows PowerShell. If you decline it, the page says so.
- A folder opened from Explorer or a link reaches your open KillerShell window even when the graphics driver hangs. With no window open, a start that gets no answer from the driver ends after 10 seconds and tries once more without the graphics card, instead of keeping a processor core busy with nothing to see.
- A folder stays where you scrolled it when you switch tabs and come back, and when its files change. In a large folder both could leave you thousands of files away.
- A maximized window that you minimize and then close opens maximized the next time. It opened at its normal size.
- KillerShell pinned to its own taskbar is one icon that opens, shows its windows and unpins. Since 1.8.2 an older pin stood beside a second KillerShell icon, and unpinning one left the other.
- On Windows' own taskbar KillerShell has its icon again. In 1.8.2 it became a gray square after the first run.
- The Recycle Bin has the icon of a bin, empty or full. It had the one for a terminal whose program has ended.
- The KillerShell menu in the center of the screen no longer leaves large empty areas when you have few open windows, pinned apps or recent files. It is smaller when there is less in it.
- In Arabic, Hebrew, Persian and Urdu, what KillerShell itself writes in a terminal reads from right to left with its letters joined, where it came out backward. In Hindi and Bengali those lines are no longer squeezed.
- In those four languages the file search box is as wide as in the others. It opened at its narrowest.
- In Performance, a graphics card keeps its readings when its driver restarts, as in a driver update. They moved to a card named "Unassigned GPU counters" and the real card stood still.
- Performance's graphs stop sliding while nobody can see them: other windows cover KillerShell, the PC is locked or the screen is off. The readings go on, so the lines have no gap when you look again.
- Performance leaves out graphics adapters that Windows marks as virtual displays.
- After you change the language, open tabs such as Performance and This PC change their names too, and the KillerShell taskbar picks up an icon that a program changes while its window is open.
- In List view, Home, End, Page Up and Page Down go through the whole folder. They never got past the files in view.
- The file picker lists your pinned folders and drives as soon as it opens, where one slow network drive kept that list empty for several seconds and then cut it short. A second click on the sort button closes its menu.
- Photos stay sharp when you make the whole app larger or drag the details pane larger.
- In Startup apps, the tick box of the selected program shows in the Light theme, where it had the same color as the row. In Blood, Greed, Cyanotic and Ectoplasm, an empty one is no longer faint.
- An address or name you select in Settings to copy it can be read in the Light theme. Its letters turned white on a pale color.
- With the KillerShell taskbar off, Clock font in Settings is gray like the settings around it. It looked as if you could still change it.
- No key puts a frame around a whole file list, folder tree or editor. Buttons and rows keep theirs, and with a Windows contrast theme on, the panes do too.
- Closing the keyboard shortcuts or About no longer leaves a focus ring over the window when a link in the card had the keyboard.
- A second right-click on the icons beside the folder tree closes the card it opened. The card closed and came straight back.
- The F1 shortcuts show long keys in full, such as Ctrl+Shift+Up / Down / PgUp / PgDn. Their end was cut off.
- The messages about a failed install or uninstall and about a second installed copy keep their line breaks in every language. They ran together into one block.
- A translation file given with `--lang-file` loads even when it has texts KillerShell no longer uses, and a notice names the ones left out. One such text made it refuse the whole file.
- The keyboard on the F1 card works without a mouse. Tab goes through the keys that have a shortcut, the line below says what each one does, and a screen reader reads it. A layer you pick, such as CTRL, stays when you press a key, where it went back to BASE.
- The violet shortcut group is lighter in most dark themes, where it was hard to read. The red of delete buttons, errors and a card's X is lighter there too, and darker in Light and 98SE.
- With a Windows contrast theme on, error messages, the bars of tools such as Processes and Registry, and the word that marks an administrator window can be read. They kept the KillerShell theme's colors.
- In Trash Polka, About, What's new, the folder picker, and the process and service details show the theme's artwork where they were plain gray or black. The theme has its name in every language, in the saved storage report too.
- In the 98SE theme, the window's gray border is even on every side. It was missing around the title bar, most of all beside the window buttons. In every theme, the last tab keeps its right edge whatever the window's width.
- The open tab and the page it belongs to have one color where they meet, with the tabs on top or below, in Performance too. The shadow that says there is more to scroll darkened one of them, and now runs only beside the tab.
- When the app is larger or smaller than 100%, the page no longer covers the top edge of the footer, and the plus on the new tab button is always whole. At some sizes it lost a line or was empty.
- In compact mode the panes and their tabs keep the same gap to the top of the window as to its side and foot. They touched the top edge.

### Changed
- Settings is one list of 21 pages in place of two lists and their tabs. The search in its title bar (Ctrl+F) finds pages and single settings by their words, opens the page there and marks the spot.
- Every Settings page has an icon for each setting and headings that fold what is under them, and a long page starts with its less used parts folded. An update says what it is for and how far it is, and a paired Bluetooth device is listed once.
- The Settings window opens narrower, and tall enough for its whole list when the screen has room. Once you resize it, it opens at your size.
- In the taskbar, Alt+Tab and Win+Tab, a KillerShell window has the name and icon of what its active tab shows, such as the folder, Performance or the open file, where they all said KillerShell. On Windows' own taskbar an installed KillerShell keeps its shell icon.
- On KillerShell's own button in its taskbar, a Shift+click or a middle-click opens a new window. The middle-click closed the window.
- An administrator window's name starts with "Escalated", and on the KillerShell taskbar the button of every window that runs as administrator glows red, whichever program it is.
- The taskbar clock on Large fills the bar in every style, and the text clock then shows the time over the date. LED digits and flip cards are bigger on Small and Medium too.
- 31 kinds of files have an icon of their own, whichever program opens them, such as text, PDFs, pictures, music and archives. They are sharp at every Windows scaling and take the color you pick for the folders, in the setting now called Icon color.
- In Explorer, the files that KillerShell opens have these icons in black. After an update, a type you had already picked an app for keeps the text icon, so Windows doesn't ask you about it again.
- The Light theme's accent colors are highlighter inks, which fill buttons, switches and selected rows and mark headings and the open tab. Links, icons and small text are dark, so every accent is easy to read. Text boxes and drop-downs are paler than the window around them.
- A main button, such as OK or Search, is filled with the accent, and the ones beside it, such as Cancel, are solid gray without an outline. When KillerShell asks before it deletes or discards something, that answer is red, and if it can't be undone, Enter picks Cancel, which has a frame around it. 98SE and Trash Polka keep their own button styles.
- The whole title bar and the footer grow when you make the app larger, with the icon, KillerShell's name and the window buttons, in every theme. They kept their size while everything between them grew. In 98SE the buttons beside the tabs fill the bar. Dialogs, tooltips and the Settings window grow too, as far as the screen has room. Letters are sharp again when you go back to 100%.
- A thin line parts the version, PORTABLE and the copyright in the footer, and in 98SE they are easier to read.
- Every button, on a toolbar too, now shows clearly when the pointer is over it.
- One soft shadow runs around the open tab and its page, in the Settings window too, and it is lighter in the Light theme. 98SE stays flat.
- Animations follow KillerShell's own setting alone, so they also run on a PC where Windows' animation effects are off. Menus fade in without sliding, dialogs fade out as they close, Settings and new tabs fade in, and the headings in Settings slide open. Everything moves at the same speed as in the other Killer apps.
- Film Grain works in the 98SE theme too. It's on the white areas, such as the file list, the editor and the text boxes, and the gray surfaces stay clean.
- Some buttons have an icon that fits what they do better, such as an eraser for clearing a terminal, two halves for Split pane and a window with a gear for PC Settings. On a folder's right-click card, "Open folder" now says "Open in new tab", which is what it does.
- The app icon is redrawn with a brighter edge, to match the other Killer apps' new icons.
- The KillerShell menu has rounder corners where it draws its own, as in a virtual machine or on Windows 10.

### Added
- Remote connections, under System Tools, keeps your PCs and servers in groups and imports them from Remote Desktop, .rdp files and your SSH config. You can also find them in the KillerShell menu and pin them, and KillerShell never asks for a password or saves one.
- Clipboard history keeps the text, pictures and files you copy while the KillerShell taskbar is on, and Win+Alt+V opens it, or Win+V with a switch in Settings. Search it, pin what you need again, and paste with or without the formatting.
- The clipboard history is on from the start, encrypted for your Windows account, and deletes what is older than 7 days. What a program marks as private never gets in, and turning it off deletes all of it.
- The sidebar's right-click card has Autohide rail: while the folder tree is closed, the icons beside it slide out of the window and come back over the panes when the mouse rests at that edge. In compact mode they always stay.
- Settings has a switch between the Killer icons and Windows' own for files, folders, drives and the Recycle Bin, in the lists, the folder tree, the tabs and the file picker. In 98SE the Killer icons are pixel drawings of their own.
- When you pick a picture for the desktop background, the file picker shows the selected one beside the list.
- The KillerShell menu lists the other Killer apps you have installed, in a section of their own.

## [1.8.2] - 2026-12-23

1.8.2 puts KillerShell's settings and Windows' settings in one window, with an updated style for the tabs down its left side.

### Fixed
- The KillerShell taskbar no longer vanishes now and then during the day, and it comes back after a screenshot tool's capture instead of staying hidden until you click the screen.
- KillerShell no longer gets slower the longer its performance page stays open, until holding Backspace in a terminal barely moved. The shortcut list now names Esc, which clears the whole typed command (Ctrl+U in WSL).
- Scrolling is faster in big folders, the folder tree and folders full of photos, and every notch of a fast wheel spin counts. In the icon view of a big folder, End goes to the last file instead of freezing KillerShell.
- With monitors of different sizes, a maximized window fits the one it is on. On a monitor bigger than the main one it ran past the right edge and hid the minimize, maximize and close buttons.
- A taskbar button's right-click card has Move, so the arrow keys can bring back a window that opened off the screen. The text clock fits a left or right taskbar at its thinnest, and the notification area shows one KillerShell icon instead of two while a window is open beside the taskbar.
- Uninstalling with a KillerShell window open tells you to close it, instead of saying that another installation was in progress.
- With Theme all windows off, turning film grain on or off in one window no longer replaces the theme you saved from another window.
- Ctrl+Shift+0 puts the app back to 100% size, where it did nothing before, and the footer's links work with Tab and Enter.
- On the performance page, a card stays visible while you drag it, whichever card it is. The "Unassigned GPU counters" card for the software renderer that is part of Windows is gone.
- When KillerShell reopens your tabs, the folder tree marks the folder you were in, and the star is filled in every pane whose folder is a saved place.
- Copying a big folder from a slow source, such as a remote desktop's drive or a network share, starts sooner.
- In the file list and the file and folder pickers, a long name ends in "..." instead of being cut off. The file picker shows pictures as small pictures, the right way up, and doesn't download one that is only online.
- In right-to-left languages, a long tab title or file name shows its beginning instead of its end, and shortcuts on tiles and drive letters in the file picker keep their order.
- With KillerShell running as administrator, Windows settings such as the clock can be changed on a PC with two environment variables whose names differ only by case, such as HTTP_PROXY and http_proxy.
- On 98SE, folders in the file list are sharp on a monitor scaled above 100%. Switching to the Light theme with a Yellow or Orange accent also outlines the accent text already on screen.

### Changed
- App Settings and PC Settings are one Settings window, with KillerShell's own tabs first down the left side and Windows' under them. It can be resized, and the KillerShell window stays usable while it is open.
- The Windows settings are in eight categories, with each category's pages as tabs across the top. Night light, light and dark mode, and the keyboard have pages of their own.
- On a PC whose monitors have different scales, KillerShell's windows are sharp on every one of them, and change size as you move them across.
- A folder opened from Explorer opens as a new tab in the KillerShell window you were using, and only gets a window of its own when no open one can take it.
- The new version now finishes an update itself and opens KillerShell again. If an update doesn't go through, KillerShell says so and offers the report and the download page.
- Taskbar buttons can be dragged into any order, and pinned programs keep their places next time. The taskbar's right-click card can hide the names, and clicking the clock shows this month's calendar.
- A tab you drag shows where it will land before you let go. Each edge of a tiled pane can be dragged without resizing the panes that don't touch it, and the grip on a single-tab pane is easier to catch.
- Over a remote desktop, the drives of the PC you're connecting from have a group of their own in the folder tree, named for that PC.
- Right-clicking a text box opens a card with cut, copy, paste, undo, redo and select all. On most themes, the ring around the control the keyboard is on is easier to see.

### Added
- The KillerShell menu can open in the center of the screen, with your open windows, pinned apps and recent files. Type to find apps, files, settings and commands, or to work out a sum.
- The Windows settings have a Windows Update category: check for updates, install all of them or one at a time, and see what was installed before.
- The taskbar can be a dock: a bar that floats centered on its edge and grows as apps open. Start, apps, the tray and the clock can go in any order, and the clock comes in three sizes.
- Alt+Tab and Win+Tab can each show your open windows as a carousel or as a grid of live pictures, Win+E can open KillerShell, and Win+Enter its terminal. Windows keeps all four until you choose otherwise in Settings.
- The Windows settings have new pages for notifications, storage, this PC's name and hardware, printers, installed apps with uninstall, and whether apps may use the camera, microphone and location. The Colors page sets Windows' accent color and transparency.
- Drag a program, shortcut, file or folder from a file window, the desktop or the KillerShell menu onto the taskbar to pin it there.
- The taskbar's Bluetooth card connects headphones or a speaker with one click and moves the sound to it. The Sound card lists everything sound can play on, to switch with one click.
- Menus, cards, tabs and the clock's calendar slide and fade as they open and move. Settings has an Animations tab for fades and slides, fades only, or off, and for how fast they run.

## [1.8.1] - 2026-12-17

1.8.1 moves the settings tabs down the left side, makes the taskbar smaller by default, and brings back the Wi-Fi and Bluetooth pages.

### Fixed
- The Wi-Fi and Bluetooth pages in PC Settings show the radio, its networks and devices again instead of failing to read them.
- The KillerShell menu has its rounded corners and shadow on PCs where Windows draws none, such as virtual machines without a graphics card and Windows 10.

### Changed
- App Settings and PC Settings list their pages down the left side, as tabs that open into the page, with one column of settings per page. PC Settings is no longer as wide as all its tabs put together, and its dropdowns and sliders are no wider than they need to be, but wide enough to show the longest choice whole unless it is wider than the page.
- The taskbar's clock and its date and time formats have a Date and time tab of their own in App Settings.
- The KillerShell taskbar starts at 32 pixels instead of 40 and can now go down to 24. App Settings calls the slider Taskbar size and shows the size in pixels.

## [1.8.0] - 2026-12-16

1.8.0 adds a KillerShell taskbar and desktop you can turn on, panes you tile by dragging tabs, undo for file operations, document previews, and PC Settings.

### Security

- Administrator saves require a fresh confirmation of the destination and verified content. The save helper refuses legacy silent requests and only writes existing local files it can safely identify.

### Fixed
- Moving folders no longer removes empty source folders when their destinations could not be created. Interrupted cross-volume moves retain recovery copies and report where they are.
- Extracting an archive preserves folders created by another program while extraction is running. Folders named with an archive extension open normally.
- Undo checks that a moved item is still the same file or folder, keeps failed items available for retry, and avoids overwriting an occupied original path.
- A slow network sign-in no longer overrides a later navigation. Leaving an archive stops its background listing.
- A whole drive or network share can't be deleted, cut, moved or renamed from a file list. Deleting a mapped drive from This PC would have erased everything on it.
- Opening a OneDrive folder or searching inside its files no longer downloads the online-only ones.
- Uninstalling no longer fails when a KillerShell window closes just as the uninstaller checks for open ones.
- Windows can eject a drive while KillerShell has it open, and This PC and the sidebar keep up as drives come and go.
- In Arabic, Hebrew, Persian and Urdu, names, sizes and dates read in the right order throughout, and arrows, the Left and Right keys and window edges work on the side you expect.
- A folder that is still loading finishes in its own pane when you move to another one.
- Open with and Give access to are filled in on Windows' own right-click menu, instead of showing one blank entry.
- A folder can be renamed to change only its capital letters.
- A box ticked in App Settings through Narrator or another screen reader saves.
- Changing the language also changes the right-click menu on files, the date headings in an open list, and the file picker's places and file types.
- KillerSearch closes when you open a menu from the keyboard, instead of covering it.
- Files that arrive in an empty folder fill the row or column instead of stacking up in the middle.

### Changed
- The function keys do what they do in the rest of Windows: F4 opens the address bar, Ctrl+F4 closes the tab, F6 moves between panes, F10 is the menu bar and F11 is compact mode. Storage moved to Shift+F4, the performance monitor to Shift+F11, and Show in Explorer to Ctrl+F6.
- The pane buttons in the footer are gone. Ctrl+Shift+P splits the current pane, Ctrl+Alt+Left puts panes side by side, Ctrl+Alt+Up stacks them, and a pane closes with its last tab.
- App Settings is split into three tabs: General, Taskbar and File associations.
- The tray icon is there whenever KillerShell runs, the KillerShell taskbar on its own included, and its Exit closes every window and the taskbar. Close to system tray is gone, so closing a window closes it.
- In the Black theme, panes are lighter than the window behind them and menus are lighter than the panes. In the Light theme, the shadow where a pane has more to scroll is softer.

### Added
- Show the KillerShell taskbar, on the Taskbar tab in App Settings, puts a bar on each monitor you choose, with live previews, pinned programs, the clock and the system tray. Buttons group by program and drag into any order, and a full bar grows a second and third row. Pick its edge, size and color, for every monitor at once or each on its own, and hide the Windows taskbar if you like. Buttons show names or icons alone, and the bar can have a theme and clock format of its own. The clock can be text in a font you pick, an analog dial, glowing LED digits or flip cards, in any of a dozen colors, with or without seconds. Right-click the bar to auto-hide it, move it to another edge, or open Processes or its settings, and right-click a tray icon or the clock for its menu. The bar makes way for a full-screen app in front on its monitor. If the KillerShell taskbar is ended, an open KillerShell window brings the Windows taskbar and wallpaper back, and `KillerShell.exe --restore-taskbar` does it by hand.
- Show the KillerShell desktop, on the same tab, puts your wallpaper and desktop icons on every monitor with KillerShell's theme and right-click menu. Icons stay where you drag them.
- The KillerShell button on the taskbar opens a launcher of every app on the PC, with search, pins, the Run box, the power buttons and the window rail's tools along its top. The Windows key and Win+R can open KillerShell's own.
- Drag a tab to a pane's edge to split it into halves, quarters, or three over one, or to the window's edge to take the whole side. Drag the gap between panes to size them. A pane with one tab hides its tab row, and resting the pointer on that edge brings out a grip that works like the tab. The layout comes back at the next start when KillerShell remembers your tabs.
- Ctrl+Alt+T splits the pane and opens a terminal in the new one, and Ctrl+Alt+F does the same with a file list, both on the current folder. Ctrl+Alt+Shift and an arrow moves the tab to the pane on that side, making one if there isn't one.
- Undo takes back a copy, move, rename, new folder or delete, up to the last 20, and redo does it again. Right-click the empty part of a folder for both. A permanent delete can't be undone.
- PC Settings, with the other system tools, changes your monitors, sound devices and volume, power, network addresses, background and wallpaper slideshow, clock, time zone, date and time formats, startup programs and default apps in a window of its own. Windows asks you to confirm a new default app in its own settings.
- PC Settings also joins Wi-Fi networks, pairs and forgets Bluetooth devices, switches between light and dark mode, warms the screens at night for the hours you pick, and sets pointer speed, scrolling, the touchpad, key repeat and the keyboard layout. Its Accessibility tab turns on high contrast, reduced animation, sticky keys, and the pointer locator and hider.
- Read a PDF, Word, Excel or text file in the details strip without opening it. Videos, PDFs and Office files show thumbnails too.
- The Recycle Bin opens in a tab, where you can restore items or empty it.
- The magnifier in the title bar, or Ctrl+K, finds the admin tools, terminals, text editor and window commands by name, including the names Windows uses. In a terminal it's Alt+K.
- Phones and cameras show up in This PC while they're plugged in. Copy files either way, and rename, delete or make folders on them.
- Network, in the sidebar, lists the computers on your network and their shared folders. Right-click a shared folder to give it a drive letter.
- Rename several files at once with F2, and they become Trip (1).jpg, Trip (2).jpg and so on.
- Pause a copy, a move or a permanent delete, and resume it where it stopped.
- New, on a folder's right-click menu, makes a text document, a shortcut, a zip, or any file type your other apps add.
- Eject, on the right-click menu of a USB drive, memory card, disc or disc image. If the drive is in use, KillerShell names the program that has it open when Windows says.
- Drag email attachments, or files from a zip that's open in Explorer, into a folder. They are always copied.
- Files in OneDrive and other synced folders are marked as online only, on this PC, always kept on this PC, or not synced yet.
- Maximized windows carry the tabs in the title bar. Compact mode, on F11, slides the title bar and footer away and leaves the tabs, and the empty part of the tab row or icon rail moves the window.
- The details view can show dimensions, duration, artist and date taken, and can group files by type or size.
- Invert selection, on a folder's right-click menu, picks every file you hadn't selected.
- Folder color, in App Settings, gives folder icons one of eight colors besides black, and Theme all windows, in the theme menu, sends a theme change to every open window.

## [1.7.3] - 2026-12-10

1.7.3 makes KillerShell install through winget again, adds six languages, four of them right to left, and lists network places in the sidebar tree.

### Fixed
- Installing through winget works again. The silent install is back to the 1.6.2 install that winget last accepted: it checks the exe's signature and copies it, without the extra environment, DLL search and pinned-key checks that 1.7.0 added.
- Right-click menus open 5 pixels from the pointer, and to the left of it in a right-to-left language, at a screen edge too.
- In the file dialog, the path box reads left to right in a right-to-left language, and on 98SE the path row no longer climbs into the caption band.
- The file dialog's recent locations open with F4 or Alt+Down and the arrow keys walk them. Its path box, sort button and file list have their own screen reader names.
- The file dialog lists OneDrive below Pictures with Explorer's icon, but only while Explorer shows the account.
- A new folder made on a slow share after the timeout still opens.
- The language menu shows Brazil's flag for Português (Brasil) instead of Portugal's.

### Changed
- The language menu stays open after a pick, so you can try another language without reopening it.

### Added
- Arabic, Hebrew, Persian and Urdu, with the whole interface turned right to left, the open language menu included. Paths, commands, registry data, the terminal, the text editor and the keyboard map stay left to right.
- Hindi and Indonesian.
- The sidebar tree lists your network places, the shares Explorer shows under Network locations, in a Network group below the drives. Each opens like any other folder.

## [1.7.2] - 2026-11-29

1.7.2 fixes installing KillerShell through winget, which failed in 1.7.0 and 1.7.1.

### Fixed
- The all-users install works on a computer without internet, which is how winget tests it. A tampered or revoked copy is still refused.
- Run as administrator without internet, About shows the signature and updates are accepted.

## [1.7.1] - 2026-11-29

1.7.1 fixes installing KillerShell for all users, which failed in 1.7.0. The text editor opens files, the divider between two panes is easier to grab, and the Performance numbers hold still.

### Fixed

- Installing for all users, including through winget, no longer fails with "The running copy is not signed by the publisher." The signature check reads the running exe's real path instead of a placeholder name.
- The whole gap between two panes grabs the divider. Only its far half did, so a drag often missed.
- The Performance summary numbers are all one size, with % and KB/s drawn smaller. The percentages and network speed keep their place as their digits change instead of jumping sideways.
- A new terminal tab no longer shows a shadow at the top. The shadow appears only when there is text to scroll back to.
- With the bar hidden, a terminal or editor tab takes its screen's color instead of the toolbar's, so it no longer looks like a shadow over the page.
- The caption beside the wordmark, such as "Text Editor", sits on the wordmark's baseline instead of 2 pixels low.

### Added

- The text editor opens files with Ctrl+O or the Open tile on its card.

## [1.7.0] - 2026-11-29

1.7.0 is a UI refresh: tabs, bars, cards and scrollbars take on KillerPDF's look, and App Settings holds every app-wide choice. Updates and admin windows are locked down too.

### Security

- Updates and installs trust only the publisher's pinned signing keys. They refuse to start while a variable that can inject code into .NET is set.
- Admin tabs load their modules and prompt from an admin-only folder, checked against the copies in the exe. Admin windows keep archive previews and recovery copies in an admin-only temp folder.
- Text pasted into a terminal drops control characters, so it can't break out of a bracketed paste and run commands.
- Hidden right-to-left characters in file names show as visible codes, so "invoice<U+202E>fdp.exe" can't pass for a PDF.
- A shortcut pointing at another machine shows a generic icon, so listing a folder no longer sends that machine your sign-in.
- Explorer and rundll32 start from the Windows folder by full path, so a planted copy beside a document can't run instead.
- Archive extraction stops at a size limit, so a decompression bomb can't fill a drive.

### Fixed

- Enter opens a highlighted folder or accepts the highlighted files in the file dialog, saves in the registry value editor and terminal profiles, and picks the folder in the folder picker. Esc closes the folder picker and cancels a file conflict prompt.
- Replace prompts show Replace in red and put the accent on Cancel, the button Enter presses.
- The file dialog's Open or Save button turns on as soon as the folder is read.
- One mouse wheel notch scrolls 120 pixels and follows the Windows setting, instead of a single row in the file list.
- Clicking a folder on the Storage map responds at once, and the map stays sharp above 100% Windows scaling.
- The editor's current line no longer has a green outline running past the scrollbar.
- The active tab joins its pane without a line above 100% Windows scaling and in the lower of two stacked panes with tabs at the bottom. On Trash Polka, a moved tab and the status bar carry the ink instead of flat gray.
- On the Performance page, long hardware names wrap, the scrollbar sits in the gutter and the Network box matches its row's height. A card's height grip sits on the gap under it, and a top-row box's right-click menu is just Minimize or Restore.
- Cards fit their contents, show long tile captions in full and widen for a word too long for its tile. An edit drawer opens to the left when there's no room on the right.
- Light's text fields have a darker edge, and checkboxes and radio buttons have a dark well on every theme with a focus ring that traces the row. A selected drive tile's free space line shows on Yellow, Green and Teal.
- Chinese, Japanese and Korean text matches the size of the Latin text beside it. The title bar text matches KillerPDF's font and baseline, and dialog title shadows cover only the wordmark.
- Stacked panes, dialogs, the Fonts card and the Storage, Processes, Events and Registry toolbars follow the family's 8px and 4px spacing. The Storage footer matches the app's height.
- The terminal prompt's end arrow keeps the prompt bar's color.
- On 98SE every tab has the same Win98 bevel, and labels share one baseline. The selected tab covers its neighbors' edges and runs its sides down into the page, as in Windows 98.
- The 98SE theme menu's radio rings sit on the middle of their labels.
- The theme and language menus take the new theme's background after a theme switch.
- On 98SE the last tab keeps its right edge when the tabs fill the strip above 100% app size.
- On 98SE with the tabs at the bottom, the selected tab opens into its bar with no line between them.
- The 98SE sort dropdown is 22px tall, the Win98 field height.
- On 98SE the search panel's fields and dropdowns are 22px tall and its buttons 23px, the Win98 sizes.
- On 98SE every text field keeps its sunken bevel while tabs are open, including the address bar and the Storage path.
- A tab dragged to the other pane lands where the caret shows when some tabs are in the overflow list.

### Changed

- Tabs take KillerPDF's shape and 165px width, with rounded top corners, curved feet and an accent line along the foot. A long title fades out and scrolls to its end under the pointer.
- The title bar is 29px as in KillerPDF, the panes sit 4px from the window's edge, and their top corners curve to match the tabs.
- Toolbars have an even 4px around 24px buttons with larger icons of one size, and buttons show no outline until you point at them or switch them on. The Processes, Events and Registry bars, headers and tabs share one color, and the Registry's headers curve out of its bar like a tab's foot.
- Scrollbars float over the content both ways, and lists, tables, the editor and the terminal fade at any edge with more to scroll. 98SE keeps its Win98 strip.
- The window menu (Alt+Space) and the terminal and editor rail buttons open cards of tiles instead of text menus. Card dividers fade at both ends, and a title too long for its card fades and scrolls to its end.
- Dialogs and secondary windows have KillerPDF's tighter margins, and the keyboard shortcuts card scrolls as one page.
- The editor's text runs to the pane's right edge under a floating scrollbar. The line ending readout follows your typing and stays hidden until the file has a line break.
- Ctrl+, opens App Settings, and editing your PowerShell profile moved to Ctrl+Alt+,. Alt+B shows or hides the side panels instead of Ctrl+Shift+B.
- The About card shows the version, publisher and update check. Its settings, Clear all Data and file associations moved to App Settings.
- The Performance page's graphs run to their tiles' edges, the cards sit 4px apart and 8px from the page's edges, and every tile icon is the same size. A long reading in a narrow window shrinks its number instead of its icon.
- In Events, Processes and Services, columns open at widths that fit their contents, and Message or Path takes the extra room.
- The tab overflow chevron takes the accent on hover and while open. Its list shows each tab's icon and close X, and two tabs with the same title show their folders.
- Hiding a pane's bar (Alt+M) slides it at KillerPDF's sidebar pace, and with tabs at the bottom the bars move down with them.
- In Blood, Greed and Cyanotic, panes are lighter and their borders brighter.
- On 98SE the default button is Win98 gray with a black frame, buttons sink while pressed, and title bar buttons and column headers fill with the selection color.
- The Storage page's bar and status line are darker than the map, and the map has no dark strips between blocks.
- The portable copy's PORTABLE link is footer text between the version and the copyright. The footer links brighten under the pointer and dim while clicked.
- Folder and Storage cards say Open folder, Open in Explorer and Copy path, and Exclude folder from searches has a crossed-out eye icon.
- The theme menu's divider sits above Film Grain and Fonts, the sidebar grip fades at its ends, and the terminal's first row sits 4px below the pane's top.
- On 98SE the theme menu's rows have 4px of padding and a 4px gap between them.
- On 98SE an icon-only button is a flat Win98 toolbar button that raises its edge under the pointer, instead of a raised push button.

### Added

- App Settings holds every app-wide choice, from startup and updates to file associations. Open it from the gear on the rail or with Ctrl+,.
- Run... opens a program, folder, document or address in a box laid out like Windows' own, with recent commands. Right-click the title bar or a menu bar to find it, and press Ctrl+Shift+Enter to run as administrator.
- After an update, a What's new card shows that version's changes once. App Settings can turn it off.
- Alt+right-drag anywhere in a window resizes it, as on Linux.
- Drag a Performance card and the others move out of its way, and Escape puts everything back. Drag the gap between columns or a card's bottom edge to resize, and double-click to reset.
- Shift+Enter opens selected files with Shift held, so KillerPDF opens several PDFs together in one window.
- The title bar's card adds New window and Settings, and the menu bar's card adds Dual pane, New window, Run and Settings.
- The editor rail button's card can make a new file in the current folder.
- Export saves search results as plain text, beside CSV and HTML.
- Search boxes show a dim italic hint until you type.
- Drag a tab from the overflow list onto the tab strip to put it there, or drop a strip tab on the overflow chevron to send it into the list.

## [1.6.2] - 2026-11-23

1.6.2 makes clicks respond right away again, gives This PC drive tiles with usage bars, puts program icons in the Processes list, and fixes the Trash Polka tool pages and the 98SE look.

### Fixed

- Clicks respond right away again. The window draws on the graphics card and falls back to the CPU only under Remote Desktop or a screen-sharing agent.
- Making a new folder in the file picker no longer freezes the window on a share that stopped answering.
- A This PC tab restored from the last session lists the drives instead of opening empty, and shows the computer icon in the tab strip.
- The Performance page wraps on a narrow pane and its cards scroll to the page's foot, so nothing runs off the edge or gets cut off.
- At 110% and 125% app size the active tab joins its page without a line, with the tabs above or below.
- With the tabs at the bottom, the active tab under search results matches the status row it joins instead of showing a lighter face.
- On the 98SE theme the active tab's corners are square, so the neighboring tab's outline no longer shows as a black dot beside it.
- The footer's pane layout buttons stay visible after a click instead of filling in solid, and 98SE drops the extra divider beside them.
- An untitled document's card and tab list row show a text document icon instead of a white dot, and its title lines up with the other cards.
- On the 98SE theme the Performance page has a clean tab-page edge instead of a striped border of stacked gray lines.
- Under Trash Polka the Performance page, the Storage map, the file picker, drop-down lists and flyouts show the theme's surfaces and ink instead of flat or too-dark fills.
- On 98SE the title bar buttons, tabs, menus, dialogs, window frame and icon rail match Windows 98.
- Confirm and quit dialogs size to what they say, so a short prompt like Quit is narrower.
- With the tabs below, a list that scrolls has its bottom shadow back.
- On 98SE with the Yellow accent, turned-on card tiles show dark text instead of white on yellow.

### Changed

- The tray icon's card shows the KillerShell logo over one row of tiles, Open and then Exit, like the other cards.
- Under Trash Polka outline buttons have a solid dark face with white text.
- The document bar's settings gear opens a tile card like the other cards. The reading options flip in place and keep it open, and Indent picks its width from a list.
- The document bar's encoding picker opens a tile card with one tile per encoding, the current one filled.
- The Export button opens a small card with CSV and HTML tiles and their shortcuts.
- Storage's depth and minimum-size pickers open tile cards with the current value filled.
- The search scope chooser opens a tile card, with a fourth tile for searching within the current results.
- The terminal profile picker opens a tile card with a tile per profile and one for managing them.
- A card with exactly four tiles shows them in one row instead of three and one.
- The Trash Polka Yellow accent is a bright yellow with dark text on selected rows and turned-on tiles, instead of a brownish gold.
- The Performance card's wide setting reads Multi-column, since a wide card spans every column.

### Added

- The Performance page lays its panels out three columns across when it is at least 1200 pixels wide.
- This PC shows each drive as a tile with a usage bar and its free space, as Explorer does. The bar is green, turns yellow at 80% full and red at 95%.
- The Processes list shows each program's icon beside its name.
- Swedish and Korean interface languages. Both start as machine translations for native speakers to refine.

## [1.6.1] - 2026-11-21

1.6.1 adds the Trash Polka theme, turns the right-click menus into fast tile cards you can customize, and tightens the update checks.

### Security

- Updates check the installer's signer more strictly and only accept a release tag in the expected shape.
- Only the user who is installing can take the install lock.

### Fixed

- Right-clicking a file opens its card quickly again, even in folders with hundreds of files.
- The Mourning theme highlights selections in its original peach with dark text again, instead of pink.
- With the tabs below, the sidebar's corner menus open above the tab row instead of covering it.
- A sidebar menu taller than the file pane rises above it instead of scrolling. It scrolls only when the window itself is too short.
- The Performance Monitor shows each reading's label and value on one line, so the counters no longer crowd the card.
- Opening a PowerShell profile clears the "Asking PowerShell where its profile is" status from the footer.
- On 98SE, dialog and card close buttons are sized to the dialog's title band.
- Theme and language menu labels line up with their radio buttons and check boxes again, with even 8 px edges.
- The demo Event Viewer's startup event names the running version instead of 1.1.0.

### Changed

- Right-click menus are tile cards that show each command's keyboard shortcut. A command that doesn't apply stays in its place, dimmed.
- The System Tools rail button opens a tile card of the five tools, and right-clicking it opens the elevated launches.
- The sidebar side, details pane and menu bar choices are small tile cards with the current choice lit.
- With the tabs below, the list and the current tab join without a shadow.
- The footer copyright ends 8 px before the corner grip, the same gap as every Killer app.
- The Copy chips and Export menu rows show the theme's grain on hover.

### Added

- Trash Polka, a new theme: black with a tattoo-style ink background in any of eight accents, Blood red by default. The ink runs seamlessly from the tabs into their pages, and it fades behind the terminal, the text editor and the admin tools.
- Right-click cards can be customized. The pencil moves tiles to a Hidden drawer and back, Alt+arrow keys move a tile, and Reset restores the default.
- The file picker has a New folder button that checks the name before creating the folder.

## [1.6.0] - 2026-11-14

1.6.0 turns the right-click menus into cards with quick buttons, puts the pane layouts in the footer, makes exported search results, saved size filters and on-screen dates read the same on every Windows region, fixes dialog crashes, lost favorites and slow archive extraction, makes every killer script command work like the website's one-liner, and makes updates and the file pickers recover from more failures.

### Security

- An all-users install can apply later updates. The elevated update compared the certificate's full name against part of it and refused every release. Update signatures must now carry the exact publisher name and pass a revocation check, falling back to an offline check only when the revocation server cannot be reached. Update metadata downloads are capped at 1 MB, and an install and an update of one folder lock each other out.

### Fixed

- Clear scrollback preserves pending terminal input and running programs.
- Killer script commands restore the terminal's execution policy after the script finishes or fails.
- A favorite on a share that is offline or a drive that is unplugged stays in its place in the favorites drawer, dimmed, with a tooltip that says it can't be reached, and it lights up again once the folder is back the next time the drawer opens. Before, it disappeared at launch and the next save deleted it for good, and upgrading from a version before 1.5.0 triggered that save on the first launch. KillerShell no longer waits on such a share before its window opens; the drawer checks its favorites in the background.
- Paste refuses to copy or move a folder into itself or one of its own subfolders, the same way drag and drop already did.
- Dragging the title bar of the registry, rename, file operation, folder picker, process, service, event and terminal profile dialogs no longer crashes KillerShell when the click arrives after the mouse button is already up.
- Changing the file type in the save picker while the name box holds characters no file name can carry no longer crashes KillerShell; the name keeps its text and shows the invalid-path message.
- Changing the file type in the save picker while the name is in quotes, such as "report.csv", no longer crashes KillerShell, and the Save button turns on as soon as a full path is typed while the folder listing is unavailable.
- A per-user or portable update reopens KillerShell even when antivirus or a locked-down PowerShell stops the update helper from loading.
- A per-user update that finds another install running, or finds the installed copy changed, reopens KillerShell instead of leaving it closed.
- A failed all-users update says what went wrong, such as a refused download, another install running or a full disk, instead of Windows' "This installation is forbidden by system policy" or "Incorrect function."
- Updating KillerShell no longer removes a relaunch another Killer app scheduled for its own update.
- Clicking or pressing a key while KillerShell fades out after Exit no longer leaves it hidden in the tray, and a window hidden partway through that fade comes back visible.
- Opening the recents menu no longer freezes the window while a folder on a dead share times out. Every folder is checked at once, and one that doesn't answer within a second is left out of that opening.
- Extract All reads a zip, tar or tgz twice in total instead of once per file, so a large archive extracts in a steady run instead of looking hung. Names that escape the destination or collide on Windows are still refused before anything is written, and a name stored with a doubled slash extracts instead of refusing the archive.
- File cards open archive contents correctly and copy folder names. Windows menus refuse incomplete selections and support drive roots.
- Killer script commands such as `amort` run with their own defaults when typed with no options, and every option reaches the script as typed, so `-RetainDays 30` keeps its name and `amort -D` means the script's `-DryRun` instead of PowerShell's `-Debug`. Each command now does exactly what the website's one-liner does: it downloads the latest script to `%TEMP%` and runs it. The copy of the commands that ships with KillerShell loads ahead of one installed from PSGallery, and `peek` is available. When the download fails, the command stops instead of running an older copy left in `%TEMP%`, and a computer where Group Policy sets the execution policy shows no error. Two terminal tabs running the same command at once each run their own copy. An option such as `-N` or `-Name` goes to the script instead of choosing which script to download.
- About opens at once instead of waiting on the signature check, which can stall for many seconds on a network that drops revocation traffic; the publisher and thumbprint fill in when it finishes.
- Typing the name or path of another file in the text editor's path box and pressing Enter opens that file in the editor instead of refusing it as already existing, and a bare name such as `.env` means the file beside the open document. A blank untitled document gives its tab to the file; one with text in it keeps its tab and the file opens in a new one.
- Logs being written by another program open in the editor. An unfinished UTF-8 character no longer garbles the text, and unchanged saves preserve every byte.
- With Windows set to use Unicode UTF-8 for worldwide language support, a file saved in the older Windows encoding for your region, such as Western European, opens in the text editor instead of being refused as damaged, and saving it as ANSI writes that encoding instead of UTF-8.
- Switching to one pane and then quickly to two panes no longer leaves the second pane missing while the window acts as if it were open.
- Closing the last tab in the first pane while two panes are open folds the window back to one pane holding the second pane's tabs, the same as dragging that tab out does, instead of opening a new folder tab in its place.
- A relative address typed in the address bar, such as `..`, `Downloads` or `\Windows`, opens relative to the folder the tab is showing, and `D:` opens that drive's root, instead of resolving against the folder KillerShell was started from.
- Search here uses the chosen folder, and keyboard-opened tree menus use the focused item.
- A folder that refreshes in place, because something changed in it, you clicked back into its pane or you changed a view option, stays scrolled where you were instead of jumping to the top or to the selected item, and the folder tree no longer scrolls back to that folder while you are looking elsewhere in it.
- Opening a folder from a tab of search results drops the match count and query from that pane's footer, which kept describing the search under the folder listing.
- Pulling a USB drive or losing a share while browsing it moves the pane to This PC instead of leaving a listing of a place that is gone.
- Opening a file that is already open in the hidden second pane switches to that tab instead of opening the file a second time.
- Toggling hidden folders in the tree twice in quick succession no longer leaves tree clicks unable to navigate.
- A file that grows or changes while its folder is open keeps its selection and keyboard focus.
- A picture that can't be shown as a thumbnail is no longer locked until KillerShell closes, so it can be renamed or deleted, and it isn't read again every time its row redraws.
- Clear all Data keeps the file associations KillerShell registered, so it stays listed in Windows Default apps.
- Exported search results write dates as 2026-11-02 14:30:00 whatever the Windows region, so Thai and Finnish settings no longer produce years like 2569 or times like 14.30 in the CSV and HTML, and sizes and counts in the HTML reports keep a decimal point.
- A size filter such as 1,5 MB saved with your session loads back the same under any region, and sizes saved by earlier versions still load.
- Process start times, event times, and the dates in the file operation window and both file pickers read as 2026-11-02 14:30 whatever the Windows region, the same as the exports.
- Suggested export file names use the same date and time digits whatever the Windows region.
- KillerPivot and the killer script commands add TLS 1.2 to what the session already allows instead of replacing it, so they no longer switch off TLS 1.3 for the rest of a PowerShell session.
- The file picker loads icons and picture previews in the background, refreshes overwritten previews, and restores its position on any monitor.
- The file picker accepts a full path typed into the name box when the folder listing failed or timed out, and refuses a name no path can carry with its message even while a folder is still loading.
- A folder typed into the file picker that cannot be opened keeps its reason on the status line after the picker goes back to the last folder that listed.
- The folder picker comes back on a monitor to the left of or above the main one instead of forgetting where it was, and a spot that is no longer on any screen is pulled back onto one.
- The window menu from a right-click on the title bar or Alt+Space opens at the pointer instead of about 20 pixels below and to the right of it.
- Dragged tabs keep their current appearance and size.
- A tab dragged partway and then interrupted, by Alt+Tab or a UAC prompt before the button came up, no longer stays drawn out of its place over its neighbor. It settles back into its slot.
- Modifying a REG_NONE value edits its bytes and saves it as REG_NONE, and the value list shows its data as hex instead of "System.Byte[]". A value of a type KillerShell cannot write back says so instead of opening the text editor.
- Escape cancels the registry value editor without saving, and its close button has a name for screen readers.
- Text in the registry and confirmation dialogs follows a theme or high-contrast switch made while the dialog is open.
- Copy SHA-256 reports to the tab that asked for it, even when you switch tabs while a large file is hashing.
- An HTML export says it was exported when the file was written but no browser could open it.
- The disk and network tiles on the Performance tab show a dash when their counters can't be read, instead of a steady 0, and a machine with performance counters switched off says so.
- Storage menus follow the current selection and do not reopen from unrelated toolbar or footer areas.
- Closing a Storage tab right after clicking a square no longer writes that tab's summary into the status bar five seconds later.
- The Storage scan progress line counts folders and files in the interface language.
- Archive error messages, including names that collide on Windows, appear in the interface language.
- The Install button refuses while an update or another install of the same folder is running, the same way the silent install and the update helpers do.
- A portable copy no longer rewrites the text file icon beside itself when a different copy owns the file associations.
- A command-line search that finds exactly as many matches as its `--limit` reports `limitReached: false`.
- Edit profile finds the right PowerShell profile for a user folder with an accented name, such as José, and gives up after five seconds when PowerShell hangs instead of freezing the menu.
- A terminal tab closed right after it opens reports its shell's real exit code instead of a made-up 0.
- The terminal prompt shows the git branch in a folder that became a repository after the prompt first visited it, such as after `git init` or a clone.
- KillerPivot stores a key typed in capitals as lowercase, refuses a blank `-Name` before writing anything, keeps one `tenants.json.pivot-backup` instead of adding a new backup file on every save, and clears the per-save backups older versions left.
- Context menus and column choices support the Menu key, and accessibility toggles update their actual state. A saved place opens its card from the keyboard too, a grid column header shows when it has keyboard focus, the column chooser closes cleanly after a column is toggled, and the terminal's card opens at the caret with its current folder however it is asked for.
- CPU card titles omit the core and thread counts already shown in their details.
- Tab overflow preserves literal underscores in names.

### Changed

- Right-clicking a file or folder opens a card instead of a long list. It names what you clicked with its icon, type, size and date, puts Open, Edit, Cut, Copy, Rename and Delete in a row of buttons, and copies the path, name, folder, matched lines or SHA-256 from one row of chips. The rarer folder commands sit under Folder options, and every shortcut works as before. A selection shows how many items it holds, and empty space names the folder with its full path. Right-clicking a tab opens a card too, with New tab, Move to the other pane, Move to a new window and Close. A terminal's card puts Copy, Paste, Select all, Clear, Open folder and Close in its row of buttons, a folder in the tree or in the saved places gets New tab, Explorer, Terminal, Search and Copy path, and an open document gets Undo, Redo, Cut, Copy, Paste and Save. Button captions too long for their space in a language break at a syllable instead of being cut off. Processes, Services, Event Viewer, Registry Editor and Storage Analyzer open the same cards, named for the row you clicked with their everyday commands as buttons, and the Performance Monitor's card menu names the card it acts on. A folder's card has a star at its top right that bookmarks the folder. Cards are only as wide as what they hold.
- KillerSearch has a roomier form, aligned controls, a footer that adapts to narrow windows, and help that follows Search and Stop.
- Buttons are flat, without the drop shadow under them.
- The pane layout is three buttons in the footer, for one pane, side-by-side panes and stacked panes, with the current one lit, instead of a rail button that cycled through them. F10, Ctrl+Alt+Left and Ctrl+Alt+Up work as before.
- The KillerScripts module no longer keeps its own copy of the scripts, so `Update-KillerScripts` and the `-Offline` switch of `Invoke-KillerScript` are gone; every command downloads the latest script when you run it. The module is now version 1.1.0, and the `%LOCALAPPDATA%\KillerScripts` folder earlier versions filled is no longer used and can be deleted.
- Only the main window remembers your tabs. Closing a Ctrl+N window or a torn-out tab's window no longer replaces the saved session with that window's tabs, and those windows close without the quit prompt about keeping tabs, the same as an administrator window. They still ask about unsaved documents, and a remembered choice to keep Esc from closing the window still applies. Installing or updating from one of those windows, or from an administrator window, leaves the saved session alone too.
- Each folder remembers its own sort. Pick Name, Size or any other sort in a folder, or flip its direction, and that folder opens that way from then on, while every folder you haven't sorted opens by Modified with the newest on top. Search results still keep one sort per window pane.
- In dual pane each pane shows its tab strip only while it holds more than one tab, the same as a single pane, instead of both panes showing one as soon as either had two. A tab dragged in from the other pane brings the strip up as it lands.
- The two columns of Performance cards flow on their own, so a short card no longer leaves a gap under it: the next card in its column moves up to meet it. A dragged card drops above or below the card under the pointer, or at the bottom of a column, and stays in that column; the cards you didn't move keep theirs.
- Every Performance graph has its own color on every theme: CPU green, memory blue, disk amber for reads and red for writes, network magenta for sends and yellow for receives, and GPU cyan, so no two graphs share a color.
- The memory card names the installed memory by type and speed, such as DDR4-3200, instead of repeating the amount the card already shows. A virtual machine that reports neither calls it Memory.
- Single-line text fields are as tall as the dropdowns beside them, so form rows line up instead of the text boxes standing oversized. A field given its own height, such as the editor's Find box, keeps it.

### Added

- The memory graph shows cached memory stacked on top of memory in use, in the same colors and order as the bar under it, so the graph tells the same story as the bar.
- The `search` command takes `--max-seconds` like `storage` does: when time runs out it returns the matches found so far and says `"stoppedEarly":true`.

## [1.5.1] - 2026-11-01

1.5.1 hardens self-update and uninstall, stops the file picker crashing or overwriting files it could not check, fixes AltGr typing, and opens files you type into the address bar.

### Fixed

- A folder name with a curly apostrophe no longer breaks the terminal location box, the address bar's run command or the update helper, and cannot run text from the name as a command.
- An update started from an administrator's copy reopens KillerShell at normal rights. An update that is applied but cannot record its version in the registry now finishes and reopens instead of reporting failure, and putting the previous copy back after a failed update retries a busy file and survives a leftover from an earlier attempt.
- A relative folder or file typed into a terminal's location box is resolved against that tab's folder, and a path Windows cannot read says it was not found instead of failing.
- A pattern such as *.log typed in the file picker's name box and accepted with the button filters the list, as Enter does, and a listing that arrived in time is no longer reported as timed out while it is being shown.
- The command line tool exits with 2, not 1, for a path Windows cannot read, and its events list reports a reached limit only when more events exist.
- The file picker refuses to save over a file it could not check, so a slow network share can no longer skip the overwrite prompt.
- A failed update puts the previous copy back rather than reopening a replacement that failed its checks, and a canceled picker can no longer come back as OK.
- Update and uninstall helpers load PowerShell modules only from Windows' own folder, so a module planted in your Documents cannot run inside them as administrator; a failed uninstall reports the real reason and retries when a copy is still running; a stalled update says so instead of silently doing nothing; and the window no longer freezes while an update is handed off.
- The elevated part of an update compiles its helper code in a folder only administrators can open, so another program running as you cannot slip code into it, and an update that finished is no longer reported as failed when the app cannot be reopened afterward.
- The file picker no longer crashes on a typed name with characters Windows does not allow, stays responsive on a dead network path, and walks up to the nearest folder that still exists.
- Window chrome hyperlinks no longer crash when no handler is registered for the link.
- AltGr characters such as @, { and the euro sign type normally on AltGr keyboards in every box and terminal. They were being read as Ctrl+Alt shortcuts that could jump tabs, close a tab or start an export. AltGr no longer starts an export or elevation either, and left Ctrl+Alt no longer triggers the plain Ctrl shortcuts.
- An all-users update reopens KillerShell for the signed-in user at normal rights, whether it finishes or stops early. Windows was refusing that relaunch, so the app stayed closed. Files more than a day old left behind by earlier failed all-users updates are cleared when the next one is staged.
- A failed per-user or portable update reopens the installed copy, a failed hand-off tells you and offers the releases page, a stalled download ends at its deadline, and a reopened app keeps your PowerShell module path and opens its own window.
- Uninstall removes files left by a failed update instead of refusing to run.
- An update that cannot finish because the app did not close says so in its recovery report, the Update button stays off once an update has started, and a translation file can no longer give a setting the wrong kind of value.
- Updates follow the publisher's subject name instead of the installed copy's certificate thumbprint, so a renewed certificate keeps updates working.
- Self-update runs on the family update code. It keeps KillerShell's same-publisher rule and hash-checked swap, and adds signature checks inside the update helper, pinned publication folders, strict checks on the elevated request and stable-only releases. Installed paths, registry keys and the exe name are unchanged.
- Starting KillerShell from the taskbar or Start while it is hidden in the notification area brings that window back, with its tabs, instead of opening a second copy. A folder, a document or a new-window launch still opens its own window.
- The window stays in view when the tray icon cannot be added, and comes back if the icon is lost after Explorer restarts. Tray Exit closes the window the normal way so its prompts can cancel it.
- Typing a file's path into the address bar or a terminal's location bar opens it. Text files open in an editor tab, programs and scripts open a terminal in their folder with the command ready to run, and other files open in their usual app. It used to only select the file in its folder.
- KillerSearch closes when you click anywhere else in the window and stays open when you click inside it. It stayed open until you pressed Escape or clicked its button.
- A saved filter keeps its text and size when they contain a tilde.
- The file picker's Accept button can no longer fire twice: it stays off while a folder is loading or an accept is already running. A mistyped folder path now returns to the last folder that worked instead of leaving an empty list.
- Copying or moving files refreshes the other pane.
- Dates and numbers keep your Windows region format by default.
- Menus and submenus scroll when they are taller than the screen.
- A floating window keeps its rounded corners and Windows drop shadow. On monitors with different scaling, KillerShell could mistake it for a snapped window and square it off, which also removed the shadow.
- The tray icon's menu opens from the pointer upward, out of the notification area, the same way in every Killer app. A short menu no longer covers the tray icons and a taller one no longer floats about 40 pixels above them.
- Uninstalling clears the empty file-type and folder-menu entries it created in your registry. Entries another program still uses are left alone, and an empty entry that cannot be removed no longer stops the uninstall.
- The file picker's recent locations and places lists are named for screen readers.
- Keyboard focus cues respect the theme, Windows contrast refreshes are coalesced and restore frame colors, and picker selections keep text and icons shadow-free.
- Dialog title bars match the rest of the dialog in every theme except 98SE. They had their own band, a lighter strip in Light and a gradient in several dark themes, and the title bar painted its film grain twice.
- Hover tooltips clear large pointers while preserving custom placement, and keep their text when shortcut hints are off.
- Pane shadows stay in place under the app zoom, while the second pane slides and at fractional layout sizes.
- The Registry editor's Hexadecimal and Decimal options use the themed radio button instead of the plain Windows one.

### Added

- A `storage <folder>` command lists the largest folders and files, read-only, with an optional HTML report and a `--max-seconds` limit that returns a partial result.
- `search` exports to a new file with `--csv` or `--html`, and refuses a file that already exists.
- `processes` and `services` take `--detail`, `processes`, `services` and `events` take `--filter`, and `events` takes `--level`.
- `--version`, `-v` and `/version` report the version, and the command line help lists its exit codes.
- The Help page carries a full command line guide in every site language.
- Alt+drag moves any window.

### Changed

- Rail menus such as System Tools open beside the button that opened them, like the other Killer Tools apps. The theme and language menus still open in the pane corner.
- The file picker is the shared Killer Tools card, with corners that follow the theme and a soft shadow. On Windows 98 SE it no longer has a status bar.
- Dragging the title-bar wordmark of a maximized window restores the window and follows the pointer, the same as dragging the title bar.
- Cyanotic, Greed and Blood select and fill buttons in their cream with dark text, and button text follows each theme's tone.
- The close X on a tab sits 8 pixels from the tab's right edge.
- A hovered tile in icon view shows a thin outline as well as its gray fill, so the pointer's target reads as a card.
- Shared window code is lined up with the other Killer Tools apps. The tray icon can now show a silent notification, and nothing changes in how KillerShell looks.
- KillerShell's confirm dialog, About card, system menu, tray menu and high contrast handling now come from the shared Killer Tools code. They look and behave the same.
- The window chrome and caption centering come from the shared Killer Tools code. KillerShell's window behaves the same, and caption text can sit about one pixel differently.

## [1.5.0] - 2026-10-24

1.5.0 can make KillerShell your default terminal and folder opener, adds docked details and a smoother Performance tab, and makes saves, copies and installs safer.

### Fixed

- Failed document saves preserve the original and retain recovery copies when restoration fails. Administrator saves keep newer edits unsaved and cannot overwrite a later save. Saving over a file another program changed since it was opened asks whether to replace it, reload it or save a copy, with Cancel as the default.
- Failed or canceled copies and moves preserve existing destinations and recovery copies. Read-only moves retain file attributes, cancellation stops pending link moves, and cleanup leaves skipped link targets untouched. Cross-drive and mounted-volume moves stay cancellable, retain alternate streams, honor conflict choices, and report incomplete work. Canceling a permanent delete stops before the next file and reports a folder left partly deleted.
- Installation and updates verify replacements before publishing them. Signed copies require a valid update from the same publisher, and unreadable or invalid current images cannot bypass that check. Recovery cleanup verifies file identity and contents, preserves unrelated files, and lets a successful retry be uninstalled.
- Closing, updating, installing or signing out checks unsaved documents in both panes. Cancel preserves the session and live folder updates.
- Registry key renames copy the key and then remove the original instead of calling Windows' key rename, which could crash the system. Renames preserve value types, permissions and child keys, and refuse link keys or owners that a copy cannot keep. Switching between hexadecimal and decimal keeps the value unchanged.
- Text files with malformed encoding stay closed instead of changing bytes on save. Lossy saves are refused, encoding changes remain unsaved through Undo, and valid legacy and UTF-32 files round-trip unchanged.
- ZIP edits preserve permissions and attributes, distinguish case-sensitive names, and reject conflicting output paths before publication. TAR extraction validates extended metadata, and cancellation stops extraction through the final entry.
- Large expanded folders no longer freeze startup or consume gigabytes of tree controls.
- Terminal input and output stay responsive under load and when launched with redirected output. CJK, emoji and combining marks use consistent widths, unbound Alt shortcuts reach the shell, and closing a terminal releases pending work. Making a terminal shorter moves its oldest rows into scrollback instead of dropping recent output. Colon-separated color codes show their colors instead of printing stray digits. Terminal tabs follow folders whose names start or end with spaces, and WSL folders containing quotes survive tear-out, merge and session restore.
- Ending or restarting a process verifies its identity. Restart also confirms the executable is still in place and holds it until the replacement starts, so a missing file no longer ends the original first. Administrator restarts keep the original running until elevation is approved, and reused process IDs receive fresh status information.
- Terminal output cannot redirect a tab to a network share. Files extracted from downloaded archives retain Windows' internet safety mark, and CSV exports treat formula-like names as text.
- CSV and HTML exports preserve existing reports when replacement fails. File, search and storage reports declare the language they are written in, for every app language. Report columns sort from the keyboard, show visible focus and announce their sort order.
- Bundled KillerPivot verifies tenant connections, disconnects a Graph session left from another tenant when switching, reports incomplete disconnects, and preserves configuration after failed saves. KillerScripts preserves Unicode text, complete caches, and immutable script versions needed by detached child launches.
- Search remains cancellable with complex wildcards, empty folders and large text files. Background work no longer stalls search workers. Navigating while a search checks its folders keeps the new listing. Search roots are checked on their own threads, so a busy moment no longer makes every root read as missing. Unicode content search uses bounded previews and reports incomplete results; recursive search, copy and archive addition skip directory links and report counts.
- File and folder pickers remain responsive during storage reads, ignore stale results, and keep invalid input in the dialog. A folder with more than 10,000 items, or too slow to read in 10 seconds, opens with what was read and says so. Canceled administrator requests and failed file opens report errors without closing the app.
- Both panes restore their tabs and search options, including hidden tabs. Delayed tab closure stays in its owning pane without stealing focus or interrupting the other pane's folder updates.
- Service restarts finish after their tab or window closes, with failures reported or logged. Silent installation returns a retryable busy code when KillerShell is running.
- Storage scans support network and extended-length paths, and their context menu shows the full selected path. Canceled scans and stale Event Viewer loads cannot replace newer results; hidden performance tabs stop sampling, and GPU counters map to their adapters.
- Command-line JSON stays valid with unusual Unicode text, accepts an optional trailing `--json`, and reports skipped links and unreadable search paths. New windows and administrator launches preserve drive roots and recover from failed handoffs.
- Screen readers receive terminal output, selection and meaningful control names. The final terminal notification includes its latest text. Keyboard focus stays inside open cards, returns on close, skips hidden controls, and moves correctly through option groups and storage views.
- At an app scale other than 100%, the pane's sides land on whole pixels, so its rounded corners match instead of one coming out crisp and the other smeared.
- Windows contrast themes use matching system foreground and background colors, including hovered menu and dropdown text, without decorative effects, and content no longer nearly matches the window. Windows and dialogs fit small or scaled monitors, and card controls remain reachable in short windows.
- Language changes refresh both panes and hidden tabs. A single search result shows "1 match." App, installer, website and Store translations cover remaining English labels, corrected wording and shortcut documentation. Standalone uninstall dialogs use the saved language.
- Theme text, selections and accent colors remain readable, including Light Yellow and Orange. File and bookmark lists use theme content colors. Dark text fields have a deeper fill so they stand out from their surroundings.
- The website's screenshots support keyboard navigation and translated controls, its pages and command examples fit narrow screens, and its lighter film grain can be turned off (Alt+Shift+G).

### Changed

- Search opens below its title-bar button, with a KillerSearch heading, the window background, a clear accent border and one close control replacing its button. One scope dropdown chooses the current folder, open tabs, whole computer or existing results. Its compact vertical form grows with terms and filters, scrolls as one panel, and includes a sliding pattern-help drawer. Single-row pane toolbars keep the address editable, with standard sort dropdowns and responsive button overflow. Each window remembers its view settings. New folders default to Modified, newest first; Ctrl+scroll cycles list, details and icon sizes.
- Performance graphs scroll smoothly and their numbers count to each new reading instead of jumping once a second; auto-scaled graphs zoom to fit a new peak the same way. The summary boxes carry a large hardware icon in their upper right corner that shrinks, then gives way, before the reading shrinks in a narrow window, and the CPU, memory and GPU cards name their hardware beside one.
- Tabs can sit at the top or bottom of each window, with subtle corners, stable label spacing and larger close targets. With the tabs below, the current tab is part of the folder it shows: while there is more to scroll, the list's bottom shadow runs on into the tab as one fade, and the row of icons cut off at the list's foot carries on across the tab and fades out partway down it.
- With two panes open, the pane without focus dims slightly so the focused one stands out. Windows contrast themes keep both at full strength.
- Light is shades of gray with nothing white: the background, sidebar and footer are the darkest gray (#cccccc), menus and bars a step lighter, then panes, then fields.
- Dropping files on a saved place always moves them, including across drives.
- The title bar names the active tab's kind, such as File Browser or PowerShell Terminal, instead of its folder, and its right-click menu has Windows' own items, icons and Alt+F4. Toolbar icons are larger and crisp, and About sets its options out in evenly spaced pairs.
- Hovered menu and list items show their text in the theme accent, lightened or darkened only as far as needed to stay readable on the hover fill.
- Wordmarks and headings are raised with a subtle bevel in their own color instead of a dark outline. The Dark theme's red accent is the brand red again instead of a pink tint.

### Added

- Use KillerShell as the default terminal, in the About card. Console programs open in their own KillerShell window with the default terminal look, and a window closes when its program exits cleanly. Turning it off, or uninstalling, puts back the terminal you had; a choice made since in Windows Settings is left alone. Needs an installed copy and Windows Terminal, which passes the programs over.
- Open folders in KillerShell, in the About card. Double-clicking a folder or drive, or a program asking Windows to open one, opens it in a KillerShell window; This PC, Recycle Bin, Control Panel, the desktop, open/save dialogs and programs that run explorer.exe themselves stay with Explorer. Turning it off, removing the associations, or uninstalling puts back what opened folders before, including another file manager's; removing an all-users copy does that for every user, including Microsoft Entra accounts and a copy removed by SYSTEM through an RMM or Intune. A window opened for a folder leaves your remembered tabs alone.
- Details can dock below or to the right of either pane, or turn off. Filenames shrink to fit and use beveled Lacquer lettering. Details and pane layouts have direct shortcuts and right-click menus; the rail cycles one pane, side-by-side panes and stacked panes.
- Performance cards keep their own height and can be dragged into another order or into the space under a shorter card. Their right-click menu minimizes a card to its title line, sets it to one column or two, and resets the layout, and double-clicking a card minimizes or restores it. The arrangement is remembered.
- Keyboard shortcuts cover the remaining commands and appear in menus, tooltips, the shortcut card and website. Ctrl+F6 switches panes, and the keyboard map shows Ctrl+Alt combinations. About can hide menu and tooltip shortcut hints while keeping the keys active.
- Added Slovenian across the app, installer, help, website and keyboard shortcuts.
- Added optional Start with Windows and Close to system tray settings, both off by default.
- New windows open at the size and place of the last one closed, snapped size included.
- Installed copies add `killershell` to PATH and provide `--help`; portable copies remain usable by path.
- File details include image dimensions, document pages, media duration and file versions when available.
- Archive options group named ZIP, TAR and TAR.GZ creation with extraction commands. Extra copy commands share a submenu, and file, folder and empty-space menus show relevant actions.
- Added a right-hand position for the folder tree and its rail, selectable from its menu or keyboard.
- Added a New Tab button after tab overflow to open Home. Mouse Back and Forward buttons navigate folder history.
- Untitled documents and files without an extension pick their syntax colors from their contents.
- Added the Recycle Bin to saved places and crash logging for unexpected exits.

## [1.4.0] - 2026-10-15

### Added

- Files and folders can have a nickname, set from the right-click menu in the folder tree, saved places and listing. It shows as "Nickname (name)" without renaming anything on disk.
- A Film Grain switch in the theme menu turns the grain texture on or off on every surface. It is on by default.
- The maximize button opens the Windows 11 snap layouts menu.
- The right-click menu can compress files and folders to a new ZIP and extract a .zip, .tar, .tar.gz, .tgz or .gz here or into its own folder. Nothing already there is overwritten.
- KillerShell checks for updates on startup and offers a newer release in a dialog with an Always check on startup box. A Check for updates on startup checkbox on the About card turns the check back on.

### Changed

- The saved places drawer takes at most 40% of the sidebar height and scrolls past that, so a long list leaves the folder tree usable.
- The wordmarks use Punktype and Lacquer, dialog headings use Lacquer, and the interface text and footers use Killer Sans, in place of the typewriter font in the app and on the website.
- Confirm, install and uninstall dialogs use the family setup dialog layout, with a notice icon, a larger Lacquer heading and evenly sized buttons.
- Malaise file and terminal content use a slightly lighter gray, distinct from menus, pane bars and active tabs.
- The scroll edge shadows in the file list and Performance run underneath the scrollbar out to the pane edges, as in KillerScan.
- On the 98SE theme, the Open, Save and folder picker dialogs show the selected item in a status bar with a resize grip, as Windows 98 does, and their rows use the classic narrow spacing.
- The Light theme draws a softer shadow under the toolbars.
- A new tab is named for the folder it opens on instead of "new search", the new tab button reads "New tab", and the shortcut list says Ctrl+T opens a new tab at Home.

### Fixed

- Files dragged out of KillerShell drop into Microsoft Teams and other apps that refused them, because the drag now carries the same shell data Explorer sends.
- Terminal autocomplete suggestions are drawn clearly faded, so they no longer look like typed text.
- Ctrl+C in the terminal stops a running command even when KillerShell was started by a program that ignores Ctrl+C.
- Silent installs refuse an exe without a valid signature, return specific Windows error codes and reject a second concurrent install instead of reporting a general failure.
- A silent install started without admin rights, as the Microsoft Store runs it, installs for the current user with no prompt instead of failing.
- Chocolatey uninstalls run the silent uninstaller and fail with its exit code instead of opening the uninstall prompt.
- Icon-only buttons give screen readers the name from their tooltip, and controls reached with the keyboard show a dotted focus outline.
- On a small screen the window opens sized to fit the desktop instead of running past its edges.
- Resizing a dual-pane window keeps both panes visible, including with sidebars open or enlarged interface text.
- Dragging the dual-pane divider trades width between the two panes and keeps the window the same width.
- Opening the second pane near the right edge of a monitor slides the window left to make room instead of squeezing the panes, and closing it slides the window back.
- Closing the second pane on a snapped window keeps the window snapped and gives the space back to the first pane, and a later split no longer closes to the wrong width.
- The folder tree's scrollbar thumbs grow on hover, stay easy to grab while dragging, and remain clear of the content fades.
- In a narrow pane the folder path and the terminal's working folder move to their own row below the buttons, so they stay readable instead of being squeezed.
- On the 98SE theme, the interface, menus and dialog captions use Microsoft Sans Serif instead of Killer Sans and Tahoma.
- Kept app icons sharp at fractional display DPI and app zoom by caching exact pixel sizes from a covering source and aligning the final draw to device pixels.
- Submenus attach consistently to their opening rows, with native direction and screen-edge placement.
- Context menus that open upward or leftward near a screen edge sit at the pointer instead of floating away from it.
- The accent ring on an administrator window squares its corners when the window is maximized.
- Deleting the open folder from another window or computer moves the listing up to its parent and drops the folder from the tree, instead of leaving both showing a folder that is gone.
- Open branches of the folder tree follow folders added, renamed or deleted by other programs and computers, and a branch reopened after a change shows what is on disk now.
- Installed Apps lists Steve the Killer as the publisher after an update, instead of keeping the old "Steve / thekiller.net" label from the first install.
- Dialog title wordmarks keep the main window's dark halo behind the app name on the Light theme's Yellow accent, so the yellow no longer fades into the title bar.
- Active and hovered sidebar rail icons show the yellow accent with a dark halo on the Light theme's Yellow accent, instead of near-black.
- The wordmark has a soft shadow on the Light theme too, so it no longer looks thin on the light title bar, and the dark themes use the same lighter shadow as the rest of the Killer Tools family.
- The title bar icon is 27px and has its own 27px image, so it is a little larger and sharper.
- Button gradients start at the outline color and darken toward the bottom, so a hovered button no longer looks darker than its border.
- Long checkbox labels in dialogs wrap instead of running past the edge.
- Reworded the Clear all data prompt to list what it deletes in parentheses, in every language.
- Centered website logos, corrected current features and documentation, and refreshed the website and README with 1.4.0 screenshots and matching captions.
- Menu separators draw their divider line instead of leaving an empty gap.
- The Select, OK and Save buttons in the folder picker, rename and terminal profile dialogs use the family outline button instead of a solid dark block.
- Context menus use Killer Sans UI like the rest of the interface instead of Segoe UI.
- Opening a file in KillerShell from Explorer no longer leaves an empty tab beside it, and a launch whose paths cannot be opened lands at Home.
- A folder that fails to open reports it on the status line instead of leaving the tab blank.
- The --cli registry command accepts short hive names such as HKLM and HKCU, so the documented example works.
- Opening the second pane from a terminal, editor or tool tab starts it at Home instead of an empty tab.
- Search and piped tabs keep their search icon after the search finishes.

## [1.3.2] - 2026-10-07

### Added

- Bash prompts match the PowerShell style, identify the WSL distribution, and support theme colors, Git status, and prompt editing.

### Fixed

- "Open terminal here" launches Ubuntu and other WSL distributions correctly.
- Ubuntu browsing no longer loops through "Opening..." when folder monitoring is unsupported. Folder loading shows a busy indicator, background refreshes preserve selection, and unreadable folders report an error.
- Pinned places resize immediately when folders are added or removed.
- Light wordmarks match the family shadow settings. Only the yellow accent keeps its shadow.
- Context menus match KillerPDF's sharp text, shadows, and fades. Rail right-click menus align 8 pixels from the side and bottom content edges.

## [1.3.1] - 2026-10-07

1.3.1 improves selection contrast, theme consistency and wordmark readability.

### Changed

- Filled buttons, hovered outline buttons, selected picker rows, calendar selections and accent picker pills use gradients outside 98SE, and accent swatches lift on hover.

### Fixed

- The standalone CLI builds correctly for .NET Framework 4.8.
- Selected rows in the Registry Editor, Processes and Event Viewer are readable in Light, Ectoplasm and the other themes where the text matched the highlight.
- Shared theme colors, dropdown highlights, footers, title styling and shadows match the family palette, including cream Blood, Greed and Cyanotic wordmarks. Rail flyouts sit 8 pixels from the rail and bottom content edges.
- Light/Yellow uses true yellow with neutral dark text, and only the yellow wordmark accent has a shadow.
- 98SE Red is a true maroon again, so it no longer looks like Magenta.
- Folder tabs show their icon in demo mode.
- The Close tooltip no longer covers the file toolbar.

## [1.3.0] - 2026-10-06

1.3.0 adds terminal profiles with WSL, file picker pins, a System tools rail flyout, and Ukrainian, Norwegian, and Brazilian Portuguese localization.

### Added

- Terminal profiles with a default shell, custom commands, and automatic WSL shortcuts. Browse Linux folders in the sidebar, pin them, and open a terminal there.
- Ctrl+Shift+T opens the current folder in a new browser tab. Terminal actions now have shortcuts shown in their menu, shortcut list, keyboard map, and online guide.
- File picker pins can be added, removed, and reordered. Explorer Quick Access appears in the places rail, and Open and Save remember their last successful folder separately.
- Added a silent uninstall, `/uninstall-silent`, registered as the quiet uninstall so WinGet and other package managers can remove KillerShell without a prompt.
- Ukrainian localization.
- Norwegian (Bokmål) localization.
- Brazilian Portuguese localization.
- Added yellow and magenta accents to the neutral and 98SE themes.

### Changed

- Processes, Performance, Storage, Registry Editor, and Event Viewer share a System tools rail button, with administrator actions on right-click; both menus align with the theme and language flyouts without a black outer frame.
- Improved menu and selection contrast, softened material-theme footers and 98SE footer text, matched the 98SE About bevel to the sidebar, and used subtle gray Delirium dividers.
- Both shortcut views link to the full online guide from an aligned header, with more space beside the close button.
- The language menu now shows its 19 languages in two columns, with a faint divider that fades at both ends.

### Fixed

- Linux terminals report their current folder and use the correct clear and folder-change commands. PowerShell profile actions stay scoped to PowerShell.
- On Greed, Blood and Cyanotic the folder block in the terminal prompt is drawn in the theme's own color, so its text is readable instead of light on white.
- Inactive 98SE pane toolbar buttons match the dimmed menubar.
- 98SE rows show a visible hover highlight, and selected bookmarks retain their selection while hovered.
- Ctrl+wheel changes file and folder picker views and icon sizes.
- On Dark, Decay, Greed, Blood and Cyanotic the terminal sits on a clearly darker screen than the window around it.
- On Greed, Blood and Cyanotic, menus and bars sit a clear step darker than the window, and the boxes in About use the content pane color.
- Fixed picker and dialog frame corners and kept the close X white over its red hover background.
- The uninstaller has its own taskbar button, labeled "Uninstall KillerShell", with the app icon.
- Table header corners follow pane borders and live theme changes, including square 98SE corners.
- Main window and dialog title bar icons use size-matched frames.
- With one pane open, the active tab's outline fades into the tab at its foot instead of ending in a hard line.
- Tab icons sit 2px from the tab's left edge instead of behind a wide gap.
- The portable footer button reads PORTABLE, like KillerPDF and KillerScan, and its tooltip offers the install.
- Install and uninstall windows now show the film grain and the app icon in the title bar.

## [1.2.6] - 2026-09-27

1.2.6 adds Vietnamese localization, family tab geometry, and local MCP file tools.

### Added

- KillerMCP can use the installed app to inspect files, processes, services, event logs, registry keys, and drives without changing them.
- Vietnamese localization for the app and website.

### Fixed

- On the 98SE theme the Elevated Privileges caption in an admin window's title bar is white instead of disappearing into the title bar.
- Mouse Back and Forward buttons navigate folder history again.
- Tabs use bounded left-aligned widths and continuous pane borders. The 98SE theme now matches Windows 98 pixel for pixel: tab edges and the page under them, the 4px window frame, the 18px caption and its buttons, four-color button bevels, flat toolbar buttons that raise on hover, and double-recessed wells.

## [1.2.5] - 2026-09-20

1.2.5 keeps the List view responsive in folders with thousands of files.

### Fixed

- Opening a folder with thousands of files in List view no longer freezes the app until Windows closes it; the view now builds only the columns on screen.

## [1.2.4] - 2026-09-20

1.2.4 rebuilds the file list around an Explorer-style compact view with Ctrl+wheel view cycling, moves the pane menubar toggle to the family-standard Alt+M, and adds automated test coverage across the tool suite.

### Added

- Details view has sortable Type and Created columns; Type shows the same names Explorer does. Show or hide them from the column header's right-click menu.
- Sorting Details view by a date groups the files under Explorer's headings, from Today to A long time ago. Group by date in the header menu turns it off.

### Changed

- Performance Monitor is one fixed dashboard in place of the rearrangeable tile grid: a summary strip, large CPU and RAM panels, a row per disk and network adapter that folds to one line when idle, and a card per GPU.
- Performance graphs are filled and carry a scale; send/receive and read/write are mirrored around a center line. The CPU panel shows a load square per logical processor plus live clock speed, process and thread counts, and up time; RAM shows an in use, cached, and free bar.
- Dates in the file list and details pane use the Windows short date and time format, such as 9/14/2026 10:09 PM.
- Network commands in PowerShell terminals use the same address, MAC, port, timing, and success/failure colors as KillerScan.
- The file list's List view replaces the expandable cards with Explorer's compact layout, showing a 16px icon and name per row that flow into vertical columns.
- Ctrl+wheel over the results cycles between Icons, List and Details at the ends of each mode's size range, in addition to stepping icon sizes within a mode.
- The pane menubar toggle moved from Ctrl+F10 to Alt+M, matching the family convention for hiding the chrome.
- On first launch, the interface follows the Windows display language when it is supported.
- Core tool logic is separated from its interface and covered by local release tests.

### Fixed

- Killer scripts such as `wursa` and `amort`, and the KillerShell prompt, now load in PowerShell tabs on machines still on the default Restricted execution policy. The policy is relaxed to RemoteSigned for that shell process only; AllSigned and Group Policy settings are left alone.
- About panel states, save dialog titles, details window titles, and terminal start and exit messages follow the interface language instead of staying in English.
- The storage report, install and uninstall dialogs, and file/archive operation error messages now follow the interface language instead of staying in English.
- The enabled details pane retains its height when selection is cleared, keeping the file layout stable.
- Standalone installation dialogs use the default Dark/Blue appearance; in-app prompts follow the active theme.
- On the 98SE theme the keyboard map's keys are white instead of button-face gray.
- Restored the bottom content-pane border across all tabs and scroll positions.
- Folder-picker names now show their complete text in a hover tooltip when a column clips them.
- Administrator windows keep new terminals as tabs and use a brighter theme-matched border.
- On the Sepulchre and Mourning themes the theme picker's radio ring, dot and label no longer vanish into the row's hover highlight; they turn white while hovered.
- Chocolatey package now installs the app instead of leaving the download in the Chocolatey tools folder.

## [1.2.3] - 2026-09-01

1.2.3 adds much faster elevated storage scans, completes fifteen-language coverage, and improves reliability across browsing, terminals, installation, themes, and killershell.net.

### Added

- Storage Analyzer uses a Master File Table fast path for elevated local NTFS scans, with automatic fallback to the parallel directory walker.
- Hungarian, Italian, Russian, and Kazakh localization completes the app and website in fifteen languages.
- Performance Monitor cell headers use the family open-hand and closed-hand grab cursors.

### Changed

- killershell.net's Help, Technical, and generated 90-row shortcut reference now have complete fifteen-language coverage.
- The release workflow now rejects incomplete translations, placeholder mismatches, prohibited punctuation, and inconsistent UTF-8 parsing.

### Fixed

- Installed copies register as editors for common text and configuration formats, and duplicate installations and self-update metadata are handled correctly.
- The folder tree follows external changes and navigation, while browsing-tab icons follow the current folder.
- Dual panes preserve their proportions across snapping, maximizing, and restoring.
- Terminal commands, startup screens, and prompt palettes remain correct through empty selections, early layout, and temporary session-file failures.
- Localized website markup, context-menu rendering, secondary-button hover states, and theme accent details are corrected.

## [1.2.2] - 2026-08-18

This release makes portable installs and updates safer, expands Storage Analyzer and ZIP workflows, completes localization and theme coverage, and gives the 98SE interface a substantial polish pass.

### Added

- Storage Analyzer scans can now be exported as self-contained HTML reports with the current filters, an SVG treemap, ranked folder and file tables, and a compact file-type color legend.
- ZIP archives now support creating empty folders, dragging complete folder trees out, and canceling any rewrite without changing the original archive.
- The folder tree has an independent Show hidden folders option and now lists every Windows drive, including mapped network drives; reopening the sidebar discovers new drives, and elevated windows can recover hidden mappings.
- Recycling a folder now asks for confirmation. The prompt can be disabled from the About card; individual files still recycle without interruption, and permanent deletion always asks.
- The About card now has Clear all Data, which removes saved preferences and temporary archive extractions without touching user files or the installation.

### Changed

- All thirteen app themes are complete app-owned resources and are available in HTML reports; website palettes are generated from those same XAML resources. 98SE web geometry remains deliberately deferred.
- Polish is now fully translated, and all ten non-English interfaces have complete string coverage, including Storage Analyzer, install/update prompts, and the latest file, tree, and performance commands.
- The technical website now localizes its administration and Performance Monitor content, restores native Spanish, French, and Turkish diacritics, and generates its shortcut reference from the app's bindings and English resources.
- Keyboard Shortcuts now stays inside the app window and scrolls when space is tight. It and the About card also share the family overlay spacing and close-button treatment.
- UI polish includes clearer accent-button text without hover shadows, corrected Ectoplasm selections, thumbnail-only image shadows, improved editor and terminal insets, consistent About-card borders, solid input surfaces, and corrected 98SE toolbar bevels. Shadows remain disabled under 98SE.
- Theme and language menus now sit above the footer consistently instead of opening too low against it, and the theme menu expands to fit its localized Fonts and File Associations commands.
- The technical guide now documents KillerShell's Zip Slip protections, and internal cancellation resource keys use the same spelling as their displayed text.

### Fixed

- Storage Analyzer opens normally again; initializing its new file-type legend no longer crashes the tab. Its tab uses the same theme-aware hard-drive artwork as the folder tree, its map is textured before and after scanning, and common data, package/game, font, and configuration files now use distinct colors instead of falling into gray Other blocks.
- Portable installs now distinguish fresh installs from per-user and all-users updates, honor the desktop-shortcut choice, verify the installed file before relaunch, and enforce one installed copy. Machine-wide installs and uninstalls correctly elevate, clean up the current account's older copy and registrations, and remove shared files and shortcuts.
- Performance Monitor tiles now form independent, gap-free columns with half-height graphs, a compact 2x2 hardware summary, varied metric colors, and one authoritative readout per value. Multi-series values live beside their legend keys, repeated field rows are gone, and full device names wrap on their own line. GPU memory shares one two-series plot. The 98SE tab has a full-width sunken frame that connects the card dividers and separates the active tab from the black client area.
- Scrolling file and Performance views now shadow clipped edges through the scrollbar gutter, while dense tables dissolve their content instead; Event Viewer and Processes/Services keep their header edges clear and fade only at the bottom. Folder and Registry trees fade long content before the side scrollbar; Registry also gains a visible resize handle and a slimmer default tree. Pane frames retain their top and side rails while the bottom rule stays hidden until the true end; tool scrollbars sit against that lower edge, and Processes uses the full table width.
- Dragging a real folder out of the listing no longer produces an empty drag payload; validation now accepts existing directories as well as files.
- The places drawer sizes itself from its real row and padding geometry, so the final selected row keeps its rounded bottom corners instead of being clipped by hidden list chrome.
- Process rows now stay in the correct order as live CPU or memory values change after sorting by either column.
- File-list shortcuts now act only on the focused list and current selection instead of a stale right-clicked row or another pane, and browsing tabs preserve live multi-row selections through tab changes and silent refreshes.
- Tab state capture now tolerates the brief no-active-tab state used while panes are opened, emptied, moved, or closed instead of crashing during the transition.
- Renamed files move to their correct sorted position while retaining selection and preview.
- Show hidden/system now consistently includes or filters Windows Hidden and System items plus dot-prefixed files and folders, across initial listings, live updates, renames, and both panes.
- Supported documents now use the bundled document icon instead of the KillerShell app logo.

## [1.2.1] - 2026-08-10

1.2.1 is a single-fix release, and an urgent one: in 1.2.0 every confirmation dialog closed the app instead of opening. Anyone on 1.2.0 should update.

### Fixed

- Confirmation dialogs open instead of closing the app. Deleting files, replacing an entry inside an archive, ending a process and installing the portable copy all ask before they act, and in 1.2.0 the window that does the asking died the instant it was built, taking the app and the open session with it. The actions themselves were never broken - the dialog in front of them could not appear. Its caption row was sized from a theme value that held the right number in the wrong form, which a theme file can express safely and a live theme lookup cannot. It affected every theme, and it went unnoticed through 1.2.0 because it only shows when a confirmation is actually reached.

## [1.2.0] - 2026-08-10

1.2.0 opens archives like folders and lets you write to a .zip from inside one, adds a Storage Analyzer that draws a whole drive as a treemap, and brings the theme picker to thirteen with a full Windows 98 recreation and its own period icon set - plus a KillerShell icon pack throughout, a shortcuts card that knows the app is eight applets rather than one, and a rebuilt Performance tab. It also fixes the two drag bugs that had been chased since 1.1.4: one could corrupt the process heap and take the app down, the other left the drag icon stranded on the window.

### Added

- Archives open like folders. Double-click a .zip, .tar, .tar.gz, .tgz or .gz and you are inside it, browsing with the same rows, sorting, icons and keys as anywhere else; Up climbs back out to the folder holding it. Opening a file inside one extracts a copy and hands it to whatever normally opens it, and dragging a file out drops a copy wherever you let go. No new dependencies were added for any of this, and .rar and .7z still open in whatever you already use for them.
- A .zip can be changed from inside it: drag or paste files and folders in, Delete an entry, F2 to rename one. A folder takes everything under it, and an empty folder dragged in still arrives. Nothing already in the archive is ever quietly overwritten - a name that is already taken stops the write and asks, with keeping both as the default and replacing as a tick box. Every change is made by building a complete new archive beside the original and swapping it in only after it has been reopened and checked, so a crash, a full disk or a cancel leaves the original file exactly as it was. Adding one file to a zip rewrites the whole zip, so the status line carries a percentage rather than going quiet. Tar, tar.gz, tgz and gz stay read-only and say which they are: rebuilding a tar from what this build can read would drop the links, devices and other members it does not model, and a lone gzip has nowhere to put a second file. Moving out of an archive is deliberately not offered - that would be an extract plus a delete-from-archive with no way to make the two one, and Explorer treats zip drag-out as a copy for the same reason.
- A Storage Analyzer tab, on F4 (Ctrl+F4 for an elevated scan that can read folders an ordinary account cannot) and on the sidebar rail. Point it at a folder or a drive, press Scan, and every file becomes a rectangle sized by how much room it takes - the WizTree and WinDirStat way of seeing where a disk went. Double-click a folder to zoom in, and a breadcrumb climbs back out. The scan is a parallel walk that never follows junctions or symlinks, so nothing is counted twice, and folders it is not allowed to open are counted and skipped rather than stopping it. A depth control flattens the map to the folders that matter, a minimum-size control hides the noise, and coloring switches between file type and top-level folder; all three are drawing filters, so they apply instantly and never change the totals. Right-click for open in a new tab, open in Explorer, copy path, or delete - and delete only ever goes to the Recycle Bin. The footer names whatever is under the pointer with its size and share of the map, plus the drive's total and free space.
- Seven new themes, bringing the picker to thirteen: 98SE, Ectoplasm, Decay, Mourning, Sepulchre, Delirium and Malaise. 98SE carries its own accent set, like Dark, Light and Black. All thirteen names are translated into every shipped language, except 98SE, which is a product name.
- A KillerShell icon pack replaces the Windows shell icons throughout. Folders have their own art, and the special ones are drawn as themselves rather than as generic folders: Home, Desktop, Documents, Downloads, Pictures, Music, Videos, Favorites, Program Files and Windows, plus drives and This PC. Every tab kind has an icon too - shell, admin shell, a closed shell, text editor, Task Manager, Event Viewer, Performance and Registry Editor.
- The 98SE theme draws a period icon set instead of the brand one, so the folders, drives, tabs and tool icons match the rest of the theme rather than sitting on it. Switching theme swaps the whole set live. The art is Chicago95 (GPL-3.0+/MIT, the same license family as KillerShell), upscaled with nearest-neighbor so the pixels stay pixels; `Resources\icons\98\ATTRIBUTION.md` maps every icon to its source.

### Changed

- The shortcuts card (F1) knows the app is eight applets, not one. Every binding now carries a scope - everywhere, file browser, terminal, editor, Processes/Services, Event Viewer, Registry Editor or Storage Analyzer - and both views group by it, so a key that only exists inside one tab stops reading as though it worked everywhere. The keyboard map draws the meaning that belongs to the tab you are actually on and says which scope that is above the board; hovering a key that is local to a tab names that tab. Two chords that had to be left off the map because a keycap could only say one thing are on it now: Ctrl+Shift+C is Copy full path in the listing and Copy in a terminal, and Ctrl+Shift+A adds a search term, runs a process as administrator, or selects all in a terminal, depending on where you are.
- The card's list and the keyboard map are generated from one table instead of two. They had drifted: the map showed bare F7 as "add a filter" long after that moved to Shift+F7, showed Ctrl+Shift+C as case-sensitive matching after that moved to Alt+C, and the list was missing Ctrl+Shift+F8 (elevated CMD) entirely. All three are right now, and Alt+C appears on the map for the first time.
- The Performance tab is a grid of full-size cells instead of a list of small tiles beside one big graph. Every metric is live at once, each cell can be half or full width, and dragging a cell's header reorders the grid. The layout is remembered.
- Bare F4 opens the Storage Analyzer. It used to be a third way to edit the address bar, which still answers to Ctrl+L and Alt+D.
- Files can be dropped onto the folder tree and onto a saved place, not just onto the listing - both mean the same thing dropping on a folder does. Dropping a folder on the empty part of the places drawer still saves it as a place.
- UI and theme tweaks throughout. Selected rows read as white on the accent color and hovered ones as accent on a neutral wash, consistently, and menu icons rest in the plain text color and turn accent with the row rather than sitting accent-on-accent. The Black theme draws its card and dialog borders dark again instead of ringing every dialog, card and keycap in a mid-gray box. Outline buttons are readable while hovered on every theme. The sidebar and the search panel each slide out under the window edge when closed, rather than standing still while the content wipes across the top of them. The search panel's term and filter cards no longer render their text through their own drop shadow, the performance graphs' plot wells carry the same film grain as the cells around them, and the recents dropdown draws its folder icons whole, with a remove X on every row.
- The new icons are used everywhere one is drawn: the sidebar tree, the places list, the file listing, the tab strip, the tab overflow list and recents all resolve through the same place, so nothing can end up with a different folder icon from its neighbor.
- The app icon is the Killer seashell.
- A tool's rail icon lights in the accent while a tab of that kind is open anywhere in the window - Event Viewer, Processes, Performance, Registry Editor and Storage Analyzer - so the rail tells you what you already have open instead of looking the same either way. Background tabs and the second pane count; only closing the last one of a kind puts the icon out.
- The shared KillerUI palettes are vendored into the repo instead of linked in from a sibling folder at build time. KillerShell now clones and builds on its own, the GPL source zip is complete, and the palettes stop drifting from the ones actually in use.
- `--demo` covers everything the app has grown since it was written. The invented machine gained the shell folders it was missing (Favorites, Music, Recent, Searches, Videos) plus Sysinternals, the app's own install folder and a slice of AppData, and its picture folders are now full enough to fill an icon view. Its saved places are a fixed set of fifteen, one per icon in the pack, so the drawer shows the whole folder-art set at once, and demo mode neither reads nor writes the real list. There is a second browsed tab, a picture folder, where every tile is a real image. The Event Viewer's fabricated log is 36 records across Application, System and Security and every level including Critical and Verbose; Processes and Services list 37 and 25 rows with every startup type represented; and the fabricated registry is 56 keys carrying all six value types, including the policy and service branches an endpoint actually has. As before, none of it touches the real machine - no EventLogReader, no WMI, no ServiceController, no RegistryKey.
- The invented machine's profile is `C:\Users\Demo` everywhere - the folder tree, the browse listings, the search results, the saved places, the icon map, the fabricated registry, the Task Manager rows and the Event Viewer records. It used to carry a real account name and a real machine name, which put one person's directory layout into a public repository and into every screenshot taken from it.

### Fixed

- Dragging a file out to another application no longer corrupts memory and takes the app down with it. The object KillerShell hands to the drag was releasing every piece of data it held by freeing the raw memory handle, which is only correct when that memory belongs to us - and during a drag that shows a drag image, Windows attaches data whose memory belongs to the shell, then re-attaches it repeatedly as the drag moves. Freeing that does not raise an error; it damages the process heap, so the crash landed later and somewhere unrelated, as a heap fault inside Windows itself rather than anything pointing back here. Releases now go through the OS routine that respects who owns what, data that cannot be safely copied is skipped rather than aliased, and every memory allocation on the drag path is checked before it is written through.
- The drag icon no longer stays stuck on the window after dragging a file into another application. Two halves, both fixed. KillerShell tells Windows the cursor arrived whenever a drag crosses its own window, but never told it the cursor LEFT - it assumed the receiving app would take over the drag image, which Explorer does and nearly nothing else does, so dragging into Telegram or GIMP left the icon painted at the window edge where the cursor exited, until the app was closed. A real exit is now reported the moment it happens, while the child-to-child crossings WPF disguises as exits are still left alone, since reacting to those is what used to crash mid-drag. And separately, the data Windows attaches during the drag carries a reference to the shell object that owns the drag image; nothing released that data when the drag finished, so even the paths that should have cleaned up could not. Every drag now releases what the shell stored the moment it completes. Chased since 2026-08-03.
- Opening any elevated tab no longer buries the desktop in Explorer windows. An admin window already refused to save the session, but still restored it, so it came up carrying every tab from the ordinary window - and each restored shell tab then asked for a non-elevated terminal inside an elevated window, which is answered by handing the request back out through explorer.exe. One stray Explorer window per open tab, every time. An elevated window no longer restores the session, matching its existing refusal to save one.
- Ctrl+F8 opens an admin terminal again. The elevated window it relaunched into built its shell profile as unelevated, so the request fell through the "non-elevated shell in an elevated window" guard and was bounced straight back out to a new ordinary window through explorer.exe - meaning every press put up a UAC prompt and then spawned an extra explorer.exe and an extra KillerShell, while the admin window itself came up with no terminal in it. Same fix covers Ctrl+Shift+F8 for an admin CMD.
- An admin shell window that fails to open its terminal no longer strips its own menubar, sidebar and tab strip, which left a file browser with no address bar and no way to tell which folder it was showing.
- Choosing icons view in the folder picker crashed the app, and its list view showed one tall column instead of Explorer's columns. The dialog was asking for a layout that only exists inside the file pane, where a dialog can never see it.
- Photos taken in portrait show the right way up. A phone writes a portrait shot as a landscape frame plus a tag saying which way to turn it, and nothing in WPF reads that tag, so every one of them sat on its side in the listing thumbnail, in icon view and in the details preview, while Explorer showed the same file upright. The tag is read now, and the three places that decode an image share one routine instead of carrying three copies of it.
- Ctrl+Shift+A on a Processes row (Run as administrator) and Ctrl+Shift+C in a terminal (Copy) can no longer be taken by the window. The window watches keys on their way down to the tab, so a chord bound in both places was always decided by the window first; the two that collide are now gated on which applet has the keyboard.
- The terminal draws the glyphs a prompt actually uses. Anything the chosen font was missing came out as a box, because the terminal resolves one typeface and draws with it directly; it now falls back per character to the bundled set and then to an installed font, with Nerd Font icons only ever resolved against a real Nerd Font so a lookalike cannot draw the wrong picture.
- Switching to another tab and back keeps the rows you had selected, and the details strip with them. No tab stored its selection anywhere, so the return trip re-bound the results list and came up with nothing selected. Each tab now remembers the paths of its selected rows and puts them back, multi-row selections included, and a folder tab that re-lists itself on the way in still gets its selection back afterwards.
- A shell or document tab can no longer end up wearing two stacked menu bars. Ctrl+F10 toggles the folder location row without going through a tab switch, so it never checked what kind of tab was showing and could slide that row open directly above the shell's own bar. Reachable in one keypress in any window that starts on a shell.
- In demo mode the details pane shows a created date for a fabricated file instead of a dash.

## [1.1.4] - 2026-08-03

1.1.4 fixes a crash when dragging files to external applications like Teams and Telegram, plus a ghost icon that persisted on the desktop after dragging to external apps.

### Fixed

- Dragging a file to Teams, Telegram, or other external apps could crash KillerShell with an `AccessViolationException` - `NativeDataObject` did not check for NULL returns from `GlobalAlloc` and `GlobalLock`, so when either failed the code would attempt to access invalid memory. Error checking and exception handling added for all Win32 global-memory operations.
- `NativeDataObject.GetData` could throw unhandled exceptions when called from a different thread (which happens when dragging to external apps), crashing the entire drag operation - now wrapped in a try-catch to return an empty medium on error, matching the same defensive behavior for in-process calls.
- The HDROP structure building could overflow with very large file paths or many files - overflow checks added to prevent negative size calculations that could cause `GlobalAlloc` to fail.
- Dragging a file to an external app left a ghost icon (the drag-image layered window) permanently visible on the desktop until the app closed - `IDragSourceHelper` manages the drag-image window lifecycle and must stay alive for the entire `DoDragDrop` call. The helper was being released immediately after initializing the drag image, before the drag even started, which orphaned the window and prevented ole32 from cleaning it up. The helper is now kept alive through the entire drag and only disposed after `DoDragDrop` returns.

## [1.1.3] - 2026-08-03

1.1.3 is a bug fix release - a file drag-and-drop that silently did nothing when dropped onto a
folder row, a rename that could scramble the details-pane preview and lose the row's selection,
a full pass fixing dragging files OUT of KillerShell (no drag image, a crash, dual-pane focus and
refresh bugs, and a drag that needed a warm-up click), and a couple of smaller context-menu and
About-card fixes.

### Fixed

- Dragging a file or folder onto a folder ROW in the listing did not move or copy it into that folder - the drop target was always resolved as the currently browsed folder, never the specific row under the pointer, so a drop onto a folder icon silently landed back in the same folder it started in and the "already there" filter then treated it as a no-op. The drop target now checks for a folder row under the pointer first and falls back to the browsed folder only when there isn't one.
- Renaming the selected file could leave the details-pane preview showing a different, wrong file's thumbnail (and could drop the selection outright) - a rename was queued as two unrelated file-system events (old path gone, new path appeared) and handled as a plain delete-then-add, which replaced the row with a brand new object. That threw away the object identity selection and the async preview decode were both keyed on, and could let a recycled virtualized row briefly show another row's already-decoded thumbnail. Renames are now matched as a pair and applied to the SAME row in place, so its identity, selection and preview all stay put and only its name/path fields refresh.
- "More Windows options" did nothing when right-clicking empty pane space instead of an actual file or folder - the context menu item has nothing to open a shell menu FOR without something under the pointer. It is now hidden from the menu entirely unless a file or folder is actually there.
- The About card's "Update available" button kept rendering with illegible text (reported repeatedly) - it was a bespoke Button+ControlTemplate trying to hand its own color down through TextElement.Foreground inheritance and a DataTrigger, both of which are exactly the kind of thing the shared `OutlineButton` style already exists to get right once. It now uses that shared style like every other outline button in the app instead of reinventing it.
- Dragging a file out of KillerShell showed a bare text cursor instead of the shell's usual dragged-icon-at-reduced-opacity - `System.Windows.Forms.DataObject`'s `IDataObject.SetData` throws `NotImplementedException` (it is written only to be read from as a drag source, never written to), which silently defeated the shell's `IDragSourceHelper`. Drags now build a real native-COM `IDataObject` (`NativeDataObject`, backed by real Win32 `GlobalAlloc`/`GlobalLock`/`GlobalUnlock`) and use `ole32.dll`'s `DoDragDrop` directly instead of WPF's own wrapper, which re-boxes whatever `IDataObject` it is given and would have thrown the fix away.
- Even with the drag image fixed as a source, dragging a file from one KillerShell pane onto another never rendered the shell's drag-image ghost - `IDropTargetHelper` (the DROP side that actually paints the layered bitmap) was never wired in; WPF's own `AllowDrop` plumbing has no idea it exists. Now wired into the window's `DragEnter`/`DragOver`/`Drop`.
- Dragging a file could crash the app with `AccessViolationException` - WPF raises its own `DragEnter`/`DragLeave` per child element crossed within the SAME window (an Image, then the Border beneath it, then the pane), but there is only one real native OLE drag session for the whole window; calling the shell's `IDropTargetHelper.DragEnter` a second time while it still considered the first session open desynced its internal state machine. `DragEnter` now only calls it once per real drag (later crossings are treated as `DragOver`), and `DragLeave` is a no-op - the real teardown happens once, in `Drop`.
- A cross-pane drop moved the file but left the pane it came FROM showing a stale copy until the user clicked back into that folder - only the ACTIVE tab is watched for filesystem changes, and the drop switches focus to the destination pane before the move runs, so the source pane's watcher stopped covering it mid-drag. The source pane's folder is now re-listed directly right after the drop.
- That same source-pane refresh then landed a whole drag late instead of immediately (drag `box.png`, it vanishes, but doesn't reappear moved until dragging `box1` next) - the destination pane's own post-move refresh and the new source-pane refresh both touched window focus without waiting on each other, and a listing whose folder's focus moved out from under it mid-flight silently discards its own results (by design, so a slow listing can't land on top of a folder you've since left). Both refreshes are now properly sequenced end to end instead of racing.
- F10 (open second pane) showed the pane but never actually moved real command focus to it - the pane-seeding code always quietly handed focus back to whichever pane had it before. F10 now keeps real focus on the newly-opened pane.
- Dragging a file needed a "warm-up" click first - clicking and dragging in one motion on a row that wasn't already selected silently did nothing. A freshly-realized row's container can still report no item for the press that lands on it (both the item-container generator lookup and the DataContext fallback could come back empty at that exact tick), so the seed the drag needs was lost immediately and never retried. The lookup is now retried once the drag actually clears the move threshold, by which point the container has always caught up.

### Changed

- KillerPrompt's path shortening kept 2 segments in full before abbreviating everything above them to a single letter, which could abbreviate a short, meaningful folder name like `code` down to `c` (`~\c\KillerShell\shell-landing`). Now keeps 3.

## [1.1.2] - 2026-08-03

1.1.2 is primarily a dual-pane release - each pane now keeps its own zoom, density, column
layout, view mode and details/preview strip state instead of sharing one, and the F10 open/close
animation (plus the gutter drag) had a full pass to fix a cluster of stretching, off-screen and
stale-state bugs - alongside image thumbnails in the file listing, the app's own themed file
dialog finally wired into Save As and exports, and a handful of smaller polish fixes.

### Fixed

- 1.1.1 shipped with the terminal and text editor's grain texture removed outright instead of
  correctly relocated (both paint their own background as one opaque fill with no exposed gap for
  a Border behind them to show through, so the fix that worked for the file listing did not apply
  here). It is now painted directly into each control's own background fill
  (`TerminalControl.OnRender`, `EditorControl.SurfaceWithGrain`), under the glyphs, so it shows in
  every blank cell without ever landing on the writing.
- Save As in the text editor, and both result-export formats (CSV, HTML), opened the stock Windows file dialog instead of the app's own themed `FileDialog` (Controls/FileDialog.xaml) - it was built as a drop-in stand-in for exactly this and simply never got wired into any of the three call sites that needed it.
- The file dialog's list/icon views couldn't be scrolled with the mouse wheel - they use a plain `WrapPanel` rather than a virtualizing, scroll-aware one, but the ListBox still had `ScrollViewer.CanContentScroll` at its default of `True` (item-based scrolling), which silently does nothing against a panel that doesn't implement `IScrollInfo`. Set to `False` so the wheel scrolls by pixels instead. The default List view still didn't scroll after that fix - it wraps into columns and scrolls sideways with vertical scrolling explicitly disabled, and a plain wheel only ever drives vertical scroll. The wheel now redirects to horizontal scroll while in that view.
- The file dialog had no rounded corners and no window drop shadow - unlike MainWindow, it never called into the DWM rounded-corner API at all (only the separate theme-border-color call was wired in). `ApplyWindowCorners` (Chrome.cs) is now shared the same way `ApplyThemeBorder` already was, so the file dialog gets both the rounded frame and, on Windows 11, the standard shadow that comes with it for a chromeless popup.
- The details pane's "path" field truncated with an ellipsis instead of wrapping, so a long path was only ever partly visible. It now wraps at word (path-segment) boundaries instead.
- Restoring a previous session's tabs could show a tab with a real title but a blank pane and "No item selected" - a single corrupt saved line (a truncated escape sequence, say) aborted the whole restore loop, which could leave that line's half-built tab sitting in the tab list with everything past the failure still at its default (not browsing, no editor, no shell). Each saved line is now parsed in its own try/catch, so one bad line is dropped on its own instead of breaking every tab around it.
- The folder tree's top/bottom edge fades read as a hard line instead of a dissolve - a plain 2-stop linear alpha ramp is more abrupt than it looks on paper against a tree full of text and icons. Both are now eased (held near-solid/near-clear at each end, most of the ramp in the middle) and taller (18/22px -> 30/34px) so the curve has room to actually read as a fade; a follow-up pass also gave both a flat plateau at their terminal value for the last quarter of the band, so the transition visibly finishes with margin to spare instead of landing exactly on the physical edge.
- Dual pane's open/close animation (F10) and its gutter drag had a cluster of bugs in the same area, all fixed together: the second pane always opened at its bare minimum width regardless of how much room was actually available; closing it could visibly grow or stretch pane A instead of leaving it alone, or leave the window oversized instead of shrinking back; F10 and the gutter drag could both push the window (or the pane itself) past the screen edge on a monitor-snapped window; the window's own resize used to snap instantly instead of animating with the pane; and a second F10 press before the previous toggle's animation had finished could leave its bookkeeping stale, compounding on every repeat press. Now: the second pane opens at a comfortable width scaled to pane A's own size (capped, never smaller than the old minimum); pane A never changes size when closing - the window always shrinks back by exactly what the second pane occupied instead, except on a maximized window (which cannot resize independently of being maximized) where pane A animates into the space in sync with the second pane's own collapse; both F10 and the gutter drag check the real room left on the monitor before growing the window, so a snapped window correctly falls back to trading space between the panes in place; the window's resize now animates alongside the pane instead of snapping; and an interrupted toggle finishes cleanly before the next one is allowed to start.
- A restored terminal (or editor/registry/processes/events) tab could show the file listing's column-heading row ("name / location / size / modified") sitting above it if the saved view mode was Details - the row's visibility was decided purely by view mode, with no idea whether a listing was even on screen, so `InitResultsView`'s own startup pass re-showed it a moment after tab restore had already correctly hidden it. Now also gated on the pane actually showing its results list, the same signal every non-listing tab already sets on activation.

### Changed

- Dual pane's two panes no longer share one results view state. Tile/row icon zoom, density, the details-view column widths/visibility, and now the list/icons/details view mode itself used to be shared across both panes (view mode was a single MainWindow field mirrored into both), so changing any of them in one pane did the same thing to the other. Each pane now keeps all of it independently, and each remembers its own across restarts.
  - First cut of this reached each pane's state through a `RelativeSource` walk up to the `FilePane` UserControl, which broke every icon in every view (list, icons, details) - the walk resolved fine for the details header (a direct, non-templated descendant) but never for anything inside the results list's own item templates, realized and recycled by the custom virtualizing panels, so the icon size binding stayed at its default and every image blanked out. Fixed by reaching the state through the `ListBox`'s own `Tag` instead - shallower, and not dependent on how the virtualizing panels manage their realized containers.
- The details/preview strip's open/closed state, dragged height, and whether the user had ever dragged it were still one shared MainWindow-wide state after the change above - opening, closing or resizing the strip in one pane did the same thing to the other, even though its content already read the right pane's own selection. Now per pane like everything else in this release, and each pane's strip remembers its own height across restarts too.
- The About card's tagline trimmed "...one tab strip and one set of keys" down to "...one tab strip", dropping the keys clause.

### Added

- The file listing shows a real thumbnail for image files (.jpg, .jpeg, .png, .gif, .bmp, .tif, .tiff, .webp) instead of the generic shared icon, decoded and cached per file (keyed on its last-write time, so an edited image's thumbnail refreshes instead of staying stale).

## [1.1.1] - 2026-08-02

1.1.1 is a bug fix release - a Registry Editor crash and freeze on HKEY_CLASSES_ROOT, a stale
file-association icon that never refreshed across upgrades, and some grain-texture regressions
in the file browser - plus expanded `--demo` coverage for the admin tools and a couple more
canned editor/terminal samples.

### Fixed

- Opening HKEY_CLASSES_ROOT in the Registry Editor tab crashed the app - the merged HKLM+HKCU classes view often has a stray key or value with an invalid name (embedded NUL, over-length) from some installer's COM registration, and `GetSubKeyNames()`/`GetValueNames()` throws for the whole call instead of skipping just that entry. That `ArgumentException` was already handled everywhere else in the tab (rename, delete, create); it is now caught in the tree-load and value-load paths too.
- Selecting a value under HKEY_CLASSES_ROOT could still freeze the app afterward (Windows shows "not responding") even with the crash above fixed - a stray HKCR entry's DATA, not just its name, can be pathologically large, and the value grid handed the raw string/hex straight to a DataGrid cell with no cap, which is a genuine multi-second-or-worse WPF layout cost for a multi-megabyte cell rather than anything that throws. The grid now caps what it displays (4000 characters, or ~1300 bytes worth of hex for REG_BINARY) and says how much was cut off; Modify still reads and writes the real, untruncated value.
- `text-file.ico` - the icon Explorer shows for every text extension (.txt, .md, .ps1, .yml, .csv, .ini and the rest of `Associations.TextExtensions`) defaulted to KillerShell - never refreshed once written next to the exe. A rebranded icon in a newer build sat unused forever unless someone unregistered and re-registered associations by hand. `EnsureFileIcon` now compares the on-disk file against the one embedded in the current build and rewrites it when they differ; a launch also refreshes it automatically when associations are already registered, so an upgrade alone is enough.
- The file listing's icon/list/details views lost their grain texture entirely after `ResultsList`'s background moved from transparent to an opaque `SurfaceBrush` (the pane-level grain layer sat behind it and got covered). Restoring it naively painted texture on top of every icon and filename instead. Fixed properly: `SurfaceBrush` and the grain are their own layers behind a `Transparent` `ResultsList`, so texture only ever shows in the gaps around content, never over it - and their visibility is now tied to `ResultsList`'s own, so a shell/editor/registry/processes/events tab activating (which collapses `ResultsList`) does not leave an opaque layer sitting over it.
- The file details strip never had a grain layer at all - added, drawn behind the field labels/values so it matches the rest of the pane's texture.
- Removed the grain layer over the terminal and the text editor - both paint their own background and every character as one opaque surface with no exposed gap, so grain there could only ever sit on top of the writing, never behind it.

### Added

- `--demo` now fabricates data for the Registry Editor, Event Viewer and Processes/Services tabs too, each reading from its own fixed fake source (`Services/DemoRegistry.cs` for the registry tree/values) instead of the real machine, the same "everything fixed, nothing live" rule the rest of demo mode already follows. HKEY_CLASSES_ROOT\.386's `PerceivedType` value in the fake registry is the same key/value that crashed the tab before this release's fix.
- Two more fabricated file bodies for the text editor demo (`.md`, `.yml`/`.yaml`), and a second canned terminal session (network triage at a client site) for a second demo shell tab, so a capture does not repeat the same script/session twice.

## [1.1.0] - 2026-08-02

1.1.0 is primarily an admin tools release - Processes/Services, Registry Editor, Event Viewer and a Performance Monitor tab all built into the shell - plus the theme/language flyout rebuild, a file details/preview strip, and other smaller additions and fixes.

### Changed

- Repo root decomposed into `Shell/`/`Controls/`/`Services/`, matching KillerPDF and Killendar. Pure reorganization, no behavior change.
- More tooltips show their shortcut (bookmark folder, hidden items, new search tab, second-pane toggle); F1 card gained missing rows (Alt+D, editor-only Ctrl+G/Ctrl+S, Ctrl+Shift+P documented as the Dual Pane legacy alias).
- The saved-locations drawer is called "Bookmarks" everywhere now, not "favorites" in some places and "saved locations" in others.
- The bookmarks drawer can be dragged smaller than its rows need, never bigger - no more empty space when you have only a couple of bookmarks.
- A shell tab's title tracks the current folder, like a folder tab's, instead of following whatever the shell happens to be running.
- The terminal bar's location field is editable: type a path and Enter sends a `cd` to the live shell, rather than only reporting where it is.
- New app icon and site branding, regenerated from the current logo art (app icon, site favicon and header/hero icon, README wordmark and banner, and the social-share image).

### Added

- A details/preview strip (toolbar toggle or Alt+P) slides out of the bottom of the file browser with size/dates/type/attributes/path and an image thumbnail (or the shell icon) for the selected item, tracking the selection live; the filename is accented in the typewriter font, the strip matches the toolbar's background, and dragging its top edge resizes the strip's height (capped at half the pane, floored at the real measured height of its fields) with the image preview widening into any leftover space, remembered across restarts; it collapses to a thin line when there's nothing to show.
- A saved document's path readout is editable too: type a path and Enter renames and/or moves the file on disk. Only available once the document has been saved at least once - an untitled document has nothing yet to rename.
- The editor's encoding readout is a picker now: click it to change what the next save writes (UTF-8, UTF-8 with BOM, UTF-16 LE, UTF-16 BE, ANSI), instead of only ever reporting what was detected on open.
- Text files get their own file-association icon instead of borrowing the app's.
- Bookmarks can be dragged to reorder, right-clicked to open a (optionally elevated) terminal there, and the drawer fades its scroll edges like the folder tree.
- **A Processes/Services tab** (issue #1), opened from its own rail icon. A live, filterable grid of every process (real CPU%, bulk-WMI command line/path/owner lookups so it stays cheap), with one icon button (tooltip + Ctrl+.) toggling the same grid to Windows services (bulk `Win32_Service` query for startup type/path/account). Right-click a row to end/restart a process or start/stop/restart a service, each behind a themed confirm dialog; the filter box matches path and user/account too, not just name. Double-click opens a details card, sized to its content and clamped so it can't grow past the screen you're on, with Previous/Next paging; every action also has a local keyboard shortcut (Delete, Ctrl+R, Ctrl+O, Ctrl+Shift+A, Ctrl+S, Ctrl+., Enter/Space).
- **Shortcut reorganization** to make room for the above: Dual Pane moved F11 -> F10 (hide menubar moved to Ctrl+F10), Processes took plain F9 (Ctrl+F9 = elevated), and Export moved off F9 to Ctrl+Alt+E (HTML) / Ctrl+Alt+Shift+E (CSV). F11 went to the Performance tab below.
- **A Performance Monitor tab**, F11 (own rail icon, no elevated variant needed - every counter it reads is available to an ordinary account), rebuilt as a Task-Manager-style master/detail layout: a scrolling column of small tiles - CPU, RAM, one per physical disk (labeled with its drive letters, e.g. "Disk 0 (C:)"), one per network adapter, one per GPU, all enumerated from the machine rather than assumed to be exactly one - each with a live one-line readout and a mini trace, and a detail panel for whichever tile is selected with a big scrolling graph (or two) and its own numeric fields. The CPU tile can switch its graph to a grid of per-logical-processor traces from a checkable right-click menu (also a direct "L" shortcut); the network graph plots send/receive as two distinct-colored traces instead of one combined line; and GPU utilization is live again, summing the "GPU Engine" counter category's `engtype_3D` instances the same way Task Manager itself does, with dedicated/shared GPU memory graphs alongside it where the driver exposes them; GPU sampling no longer re-enumerates the GPU Engine/GPU Adapter Memory counter categories every tick, which was spamming the Windows Application log with unrelated Perflib provider-reload errors - it now caches the counters and only re-scans for new instances every few seconds.
- **An Event Viewer tab**, Ctrl+F12 only (admin-only, no bare key - the Security log needs elevation). Reads Application/System/Security via `EventLogReader`, with a log/level/text filter, colored severity dots, and newest-first sort. Right-click copies a row's message or full details. Double-click opens a details card, properly sized to its content and narrower than first shipped, clamped so it can't grow past the screen you're on, with every extra field, a syntax-highlighted (AvalonEdit) wrapped raw-XML view, a one-click web search for the event ID, and Previous/Next paging - all with local shortcuts (Escape, Ctrl+C, Alt+X, Alt+S, arrow keys).
- Column headers in the Event Viewer grid, Processes grid, and the file browser's Details view can all be right-clicked to show/hide columns, through one shared menu; the choice is remembered per grid.
- A browsing tab shows its folder's real Windows icon in the tab strip itself, not just the overflow dropdown.
- Ctrl+F7 opens a new document whose save retries elevated on access denied, instead of just failing in a protected folder.
- A tab can be dragged out into its own window, or into another KillerShell window (each window is its own process; the tab is rebuilt on the other side, not moved live), with a live insertion caret showing where it will land. A document with unsaved changes refuses the drag rather than dropping the edit.
- **A Registry Editor tab**, Ctrl+F11 only (admin-only, no bare key - most of what it touches refuses a standard token anyway). Browse all five hives with a lazily-loaded tree (children load on expand, never eagerly walked), view a key's values with type-correct formatting (DWORD/QWORD shown as hex and decimal, binary as hex byte pairs, multi-string entries visibly separated), and edit/create/rename/delete both keys and values through the right-click menu or local shortcuts (F2, Delete, Enter, Ctrl+F to find a key or value name in the loaded tree, Ctrl+C to copy a name or path). Every value edit goes through one themed dialog that adapts its input to the value's type and needs an explicit Save click - nothing here auto-saves on a lost focus. Deleting a key warns explicitly that it takes everything nested underneath it with it, through the same themed confirm dialog (never a stock message box) the Processes tab's End Process already uses. The tree defaults to a narrower width and the value grid's Data column now takes the lion's share of the remaining space, so the default view no longer needs horizontal scrolling to read a long value; the value-edit dialog's Hex/Decimal radio labels are readable now (they had no explicit Foreground); and the toolbar/tree/value grid backgrounds match the pane/content-surface treatment used elsewhere in the app instead of reading a step darker, and the control's own root background is now painted PaneBrush too so the margins around those rows no longer show the darker menu background through as a black band; the tree sidebar now matches the plain main-window background instead of a content-surface tone, and the value grid's header row has rounded top corners with its own redundant background layer removed.

### Fixed

- Tab-strip overflow dropdown icons rendered as the same placeholder shape for every row; now shows the real shell icon (or a color dot for Processes).
- Recents dropdown menu icons sat flush against their labels with no gutter margin.
- A shell, document or Processes tab open at quit now reopens fresh on restart instead of coming back as a broken, state-less tab; a shell tab restored this way also gets its themed prompt now (`InitShellEnv()` runs before restore, not after).
- The update prompt uses KillerShell's own themed dialog instead of a stock Windows message box (the last one left in the app).
- A shell or document tab's bar no longer paints a step darker than the pane it sits in; the shell/document/file-listing surface itself now all sit one step below the pane, matching KillerPDF's floating-bar treatment.
- `SurfaceButton`'s `Tag="on"` checked state is visible again (it silently did nothing before, despite a comment claiming otherwise).
- Removed a stray unthemed border on the text editor's current line (the background wash already marks it).
- Clicking a bookmark while a terminal or editor tab is focused now opens a new browse tab instead of hijacking the focused tab (issue #4).
- Fixed several related bookmarks-drawer sizing bugs: a phantom extra scroll row past the last bookmark, a 1px scrollbar sliver even when nothing was left to scroll, mouse-wheel "wiggle" over a fully-shown list, and the last row's bottom edge clipping - all traced to the drawer's height converging a fraction of a pixel short of its real content; it now only ever rounds long, never short. Its open/closed state also now persists across restarts instead of always reopening shut.
- The bookmark for wherever the active tab currently is now shows as selected, and clears when you navigate away.
- The second-pane rail button has distinct open/closed glyphs instead of one static icon.
- Dual Pane's resize behavior was wrong: pane A now keeps its exact size when F10 opens the second pane (the window itself grows to fit pane B on a floating window, or splits the existing area only when maximized/snapped), the middle gutter resizes pane A only, and dragging the window's right edge resizes pane B only.
- Bare Ctrl+V in a terminal tab pasted nothing; it sent the raw control byte instead of clipboard text, since only Ctrl+Shift+V and Shift+Insert were wired to paste. Ctrl+V now pastes too, matching Windows Terminal.
- The theme flyout never landed in the right spot no matter how its placement was tuned - it was a raw `Popup`, and a `Popup`'s `CustomPopupPlacementCallback` fires before WPF has measured its content, so it kept pinning itself to the wrong corner. Rebuilt as a `Button.ContextMenu` (`ThemeFlyout`), the same construct the language menu already was and which always positioned correctly. Its content is now KillerPDF's exact RadioButton picker (Dark/Light/Black/Blood/Greed/Cyanotic) with an accent-dot row that slides open under whichever of Dark/Light/Black is active, instead of a flat swatch-button grid; the language menu got the matching RadioButton treatment. Also fixed the resulting lag when clicking a theme: `ThemeManager.LoadDict` was swapping the live theme dictionary one key at a time, firing a separate app-wide resource-invalidation pass per key (150+ per click); it now builds the combined dictionary off to the side and publishes it in one assignment.
- Three editor-bar popups (go-to-line, the settings gear, the encoding picker) and the date picker's calendar drop-down snapped open with no animation, unlike every other popup and dialog in the app; they now fade in the same 150ms as everything else.

## [1.0.2] - 2026-07-27

1.0.2 is a small bug fix release - the results scrollbar takes clicks again, Ctrl+N opens a genuinely new window instead of your last session, F7 with nothing selected opens a blank document, and the Update button's label no longer disappears when you hover it.

### Fixed

- **The results scrollbar can be clicked and dragged again.** The press handler treated anything that was not a row as empty space, started the rubber-band selection and captured the mouse - so a click on the scrollbar was swallowed before the scrollbar ever saw it, and dragging the thumb did nothing at all. A press that lands inside the scrollbar now returns before the marquee branch. The scrollbar is not empty space, it is the one piece of chrome inside that control that owns its own clicks.
- **Ctrl+N opens a new window, not a copy of your last session.** A second window runs as its own process, and that process was reading the same saved tab list the first one did, so a new window came up carrying every tab from last time. It now launches with a `--new-window` flag that skips the session restore, giving one fresh tab pointed at the folder you were in, or Home if there was not one. Both windows still write the same saved session on exit, so whichever you close last is the one that is remembered.
- **F7 with nothing selected opens a blank document instead of doing nothing.** The key only ever acted on a selection, and an empty one set a status line and returned, which from the outside was indistinguishable from a dead key. It now opens an untitled document, the same one the rail's pencil gives you. With a file selected it still opens that file, and the Edit row on the context menu is unchanged, since it is always seeded by whatever is under the pointer.
- **The Update button's label is readable on hover.** Hovering fills the button with the accent, but the label was painted in that same accent and had its own explicit `Foreground`, so it vanished into the fill. The caption now inherits its color from the button's border via `TextElement.Foreground` and the hover trigger swaps it to `OnPrimaryBrush`, which every theme already defines as white. A trigger cannot reach the button's Content by name - it sits outside the template's namescope - which is why the color is carried down by inheritance rather than set on the TextBlock.

## [1.0.1] - 2026-07-27

1.0.1 is a bug fix release - a delete no longer walks the pane up a folder, a restored tab comes back as the folder it was instead of an empty search form, a refused delete asks in KillerShell's own dialog rather than Windows', a file operation stops throwing the listing back to the top of the folder, and the toolbar stops hiding a lone button behind an overflow chevron. The selected file's full path also lands in the footer, where a trimmed name cannot hide it.

### Added

- **The selected file's full path shows in the footer.** Every view has to trim a name that will not fit - the icon grid worst of all, where a tile is as wide as the icon - and the part it trims is the tail, which is the part that tells two files apart. Selecting a row or a tile now puts its full path on the footer status line, which is the one place in the window sized for an unbounded string and which already elides from the front, so a narrow window costs you the drive letter rather than the file name. More than one selected shows a count instead. Clearing a selection leaves the line alone rather than wiping whatever a file operation just reported.

### Fixed

- **Deleting a file no longer moves you up a folder.** Deleting something in Documents left you sitting in your home folder. Refreshing the folder tree after any file operation rebuilt each node's children by clearing the collection and refilling it, which threw away the container holding the tree's selection - and WPF answers a lost selection by selecting the PARENT node, which the tree then followed by navigating there. The refresh now reconciles in place, removing only entries that actually left the disk and inserting only new ones, so the selected folder and its container survive and nothing re-selects behind you. It affected every file operation that refreshes the tree, not just delete: a rename, a paste or a new folder could move you the same way.
- **A restored tab comes back as the folder it was, not an empty search form.** The session format was still KillerFind's and had no field for browse state, so every folder tab was written out as a search scoped at that folder and restored as one: the location box showed the path, the listing was empty, and the first-run Home navigation was skipped because it only ran for a tab with no search root. The saved line now carries the current folder and a browsing flag, appended after the original nine fields so a session written by an older build still loads, and a restored folder tab is re-listed on startup. A session saved before those fields existed has no folder to resume, so the test is now whether the tab has a pattern to run at all: one with nothing to search browses its scope instead of showing an empty pane, and a scope that has since been deleted or unmounted falls back to Home. A real search tab with terms in it still comes back as a search form, untouched.
- **A refused delete asks in KillerShell's own dialog instead of Windows'.** When the shell would not recycle a file on permissions - Controlled Folder Access, a locked-down ACL, a file owned by another account - it drew its own "You'll need to provide administrator permission" box, the one piece of UI in the app that was never ours. `FOF_NOERRORUI` suppresses it, the refusal comes back as a return code, and the answer is a themed prompt offering the one thing that can still do it: an elevated retry, which starts a second instance with `--recycle`, does the delete and exits without a window. Declining leaves everything where it was. The shell's progress dialog is untouched in the interactive path, since a long recycle still needs to show something, but the headless helper suppresses it as well - it has no message pump to draw one with. The dialog also says out loud that elevation will not defeat Controlled Folder Access, which blocks by binary rather than by token, and that the fix there is adding KillerShell to the allowed apps list in Windows Security. The helper's exit code is now checked, so an elevated retry that gets refused says so in the status bar instead of looking exactly like one that worked: a UAC prompt, then nothing, and the file still sitting there.
- **The toolbar no longer hides a single button behind the overflow chevron.** In a pane narrow enough to shed exactly one button - which in practice meant Export, first in the shed order - you got a chevron that opened onto one icon. The chevron is about as wide as the narrowest button it can hide, so the trade bought no room and cost a click. Overflow now appears only when two or more buttons have been shed; below that the button stays on the strip where you can reach it.
- **A file operation no longer throws the listing back to the top of the folder.** Deleting one file out of a long folder scrolled you to the top and left you hunting for your place. The refresh after a file operation was re-listing the whole folder, clearing and refilling the collection, which resets the scroll position by definition - while the folder watcher was sitting right there patching the same listing entry by entry, which is what it exists for. The re-list now runs only where there is no watcher to do the job: This PC, demo mode, and a share that refused a watch. Everywhere else the row disappears where it stands and nothing else moves.

## [1.0.0] - 2026-07-27

**KillerShell 1.0.0 is KillerFind 2.0.0 under the name it should have had.** The 1.x line was a search box that happened to list files. This release is a shell for power users: a file browser, a terminal and a text editor sharing one window, one keyboard and one tab strip, still a single portable exe with nothing to install. Search became one of the things it does rather than the whole of it, so the name went with it. Nothing is removed and no setting moves - it is the same codebase, renamed, versioned from 1.0.0 because the product it describes starts here.

### Added

- **Windows knows what KillerShell is now.** A File associations card under the theme flyout registers the app with the shell: a ProgID, an entry in the Open With list for the 19 text types the editor handles, "Open in KillerShell" and "Open KillerShell terminal here" on any folder, drive and folder background, and the Capabilities block that puts KillerShell in Settings under Default apps. Per-user by default, all-users when the window is elevated, and taken back out by both uninstall paths so a ProgID never outlives the exe it points at. Registering is all it does: since Windows 8 the `UserChoice` key has been protected by a signed hash, so an app that sets itself as the default is either forging that hash or lying about it. The card says so and hands you to Settings, which is the only place the switch can honestly be thrown. `.bat`, `.cmd` and `.reg` get an "Edit with KillerShell" row rather than the open verb, because their double-click runs or merges them and quietly changing what that means is how someone loses an afternoon.
- **A path on the command line opens.** `KillerShell.exe "C:\some\folder"` browses it and `KillerShell.exe "C:\some\file.log"` opens it in an editor tab, which is what makes the shell verbs and the associations above actually do something. Without it every one of them would have launched the app on Home and ignored what it was asked for. `--shell` and `--cwd` take a value, so their value is skipped rather than opened a second time as a tab.
- **A text editor, in a tab.** Open any file with F7, the results menu's Edit row, or a double-click on the prompt script. It is AvalonEdit, vendored as source into `third_party/AvalonEdit` and compiled into the exe, so KillerShell is still one portable file with no runtime to install - it costs about 640 KB. Syntax highlighting, line numbers, undo, Ctrl+F find, Ctrl+G go to line, Ctrl+S save, and a right-click menu (AvalonEdit ships with none at all). Word wrap is on by default. The whole vendored tree was audited to zero compiler warnings on the way in, without suppressing any.
- **A blank document from the rail.** The pencil above the terminal button opens an untitled document in a new tab in the focused pane, for the note or the throwaway script that has nowhere to live yet. Nothing is written to disk until you save it - the first Ctrl+S is the one that asks where, and naming it is also what gives it highlighting, so a scratch buffer saved as `.ps1` comes back colored. It follows the same BOM rule as any other new file, so a script Windows PowerShell has to read gets one and a `.txt` does not.
- **Encoding is preserved, never invented.** A file is read by inspecting its bytes rather than through AvalonEdit's own loader, which hands back a UTF-8 encoding that *writes* a BOM - so a plain `.txt` or `.bat` would have silently grown three bytes at the front the first time it was saved. A BOM present is kept, a BOM absent stays absent, and bytes that are not valid UTF-8 fall back to the system ANSI codepage instead of being replaced with U+FFFD. The document bar shows the encoding and the line ending, because a script PowerShell 5.1 will read depends on both and neither is visible in the text.
- **Edit your PowerShell `$PROFILE`** from the rail menu, a shell's right-click menu, or Ctrl+comma. The submenu lists the hosts actually installed, because PowerShell 7 and Windows PowerShell do not share a profile and editing the wrong one is most of the "why is my profile not loading" in the world. The path is obtained by asking the shell binary for `$PROFILE.CurrentUserCurrentHost` rather than assuming `Documents\PowerShell\` - on a machine where OneDrive has redirected Documents, which on a managed fleet is most of them, the assumed path is a file the shell will never load. A missing profile is created.
- **Syntax highlighting for the formats a field tech actually opens**: `.bat`/`.cmd`, `.reg`, `.ini`/`.conf`/`.cfg`/`.inf`, `.yml`/`.yaml`, `.log` and `.csv`/`.tsv`. AvalonEdit ships none of these, so they are hand-written and embedded. The registry one colors a key deletion and a value deletion in the danger color, since both are one character away from the line that merely sets something. The log one lights severity words, timestamps, GUIDs, error codes and paths, and leaves everything else as body text on purpose.
- **Three toolbars, one per kind of tab.** A folder tab keeps the location row; a shell tab gets its own bar with the live working directory (tracked from OSC 7, click it to open that folder as a tab) plus new shell, elevate, open folder here, clear and fonts; a document tab gets save, undo, redo, find, go to line, wrap, a settings flyout, the full path and the encoding readouts. The location row is hidden on the latter two, where back, forward, up, the star and the sort and view buttons all act on a listing that is not on screen.
- **Editor settings** behind the gear: line numbers, highlight current line, show spaces and tabs, spaces vs tabs, and indent width. All app-wide and applied to every open document at once, because they describe how you read code rather than what one file is.
- **An editor font slot** in the Fonts dialog beside the app and terminal ones, filtered to fixed-width faces, with its own size slider. Ctrl+wheel over a document moves the same value.
- **The prompt renders on a machine with no Nerd Font.** No monospaced font Windows ships has the powerline separators or the git branch mark, and Consolas does not even have the prompt's chevron, so on a fresh machine the shipped prompt was a row of boxes. The exe now carries `Fonts/KillerGlyphs.ttf` - **26 glyphs, 2,928 bytes** - and the terminal draws a cell from it only when the font the user actually chose has no glyph for that codepoint. Their font choice is untouched; it just stops being able to fail on those glyphs. The fallback glyph is stretched to the chosen face's cell width, because a powerline separator is a solid triangle that has to butt against the next cell and the two faces have different advances. It also covers `↑` and `↓`, which the prompt draws for git ahead/behind and which ProFont IIx is missing. Bundling a whole Nerd Font would have cost 2.6 MB, 99% of it icons no prompt draws. KillerGlyphs is a subset of Terminess Nerd Font (SIL OFL 1.1, renamed as the license requires of a modified version) - see `Fonts/KillerGlyphs-NOTICE.txt`.
- **File operations.** Cut, copy, paste, rename, delete and new folder, from the keyboard, the context menu or a drag. Copy and move run off the UI thread with a themed progress card showing the current file and a real byte count, and a collision stops to ask - showing both files' size and date - with Replace, Skip or Keep both, and a "do the same for the rest" checkbox. The worker genuinely waits on that answer, so nothing is copied while the question is on screen. A move within one volume is a rename, so it is instant at any size; across volumes it copies then deletes, and only once the copy has landed. Delete sends to the Recycle Bin and Shift+Delete destroys, which is the one that asks first. Recycling is the single call that goes to the shell, because there is no other way into the Recycle Bin - and it is also what puts the operation on Explorer's undo stack, so Ctrl+Z there brings the files back.
- **Drag and drop both ways.** Dragging out of KillerShell now offers move as well as copy, so a Shift-drag into Explorer moves instead of silently copying. Dropping onto a browsed folder does real file work with Explorer's modifier rules: Shift moves, Ctrl copies, and neither means move within a drive and copy across drives. Files already in the target folder are ignored rather than prompting about a collision with themselves, and a folder cannot be dropped into its own child. On a search tab a drop still sets the scope or pipes the files, since there is no folder to drop into.
- **A visual keyboard on the shortcuts card.** F1 now opens on a LIST / KEYBOARD toggle, remembered between sessions. The keyboard draws a full board with every bound key lit in its category color, the action printed on the cap, and a caption that scrolls when it does not fit; hovering prints "CATEGORY :: action" underneath. Layer buttons switch between the base, Ctrl, Ctrl+Shift, Shift and Alt maps, and holding a real modifier previews that layer, so a chord can be found by pressing Ctrl rather than by reading. The list view is grouped under colored headings in two columns instead of one twenty-row wall. Both views are generated from one table, so a new binding shows up in both rather than being hand-copied into the card.
- **Explorer's keyboard conventions.** Alt+Left and Alt+Right go back and forward, Alt+Up goes up a folder, and Backspace goes back - none of which had a binding before, so Back and Forward were reachable only by clicking. F4 joins Ctrl+L for the address bar, Ctrl+A selects every result, F2 renames, Delete recycles, Shift+Delete destroys, Ctrl+Shift+N makes a folder, and Ctrl+X / C / V move files around.
- **F12 opens the About card**, matching KillerPDF. It was previously reachable only by clicking the version in the footer, which nobody finds by accident.
- **A "?" on the rail** above the globe, where KillerNotes and KillerScan put theirs.
- **Browse mode.** A tab opens at Home and lists what is there; double-click enters a folder or opens a file. Browsed entries land in the same collection as search results, so every view, sort, filter and command works on them unchanged. Listing runs off the UI thread.
- **Folder tree** down the left, rooted at This PC, open by default. Children load on expand, the tree follows wherever you navigate, and its width is draggable and remembered.
- **Address bar** with Back, Forward and Up, tracked per tab. Click it, Ctrl+L or Alt+D to type a path; Ctrl+O still opens the folder picker.
- **Favorites** drawer under the tree. Rail star or Ctrl+B to open, Alt+1 to Alt+0 to jump to the first ten, drop a folder on it to save it.
- **Three view modes**: list (expandable cards), icons (32px to 256px tiles) and details (sortable, resizable columns). Icons run on a virtualizing wrap panel, so a 100,000-hit search in tiles stays usable. Details columns resize by dragging any divider, on the rule Explorer uses: the divider sizes the column to its left and nothing else, and the columns to its right keep their widths and slide over. Double-click a divider to put its column back to the width it shipped with. Every column carries its own width with a filler after the last one taking the slack, so a drag can never move a column you were not pointing at. Widths are remembered between sessions, clamped so the last column can never be pushed off the edge, and the header and the rows read one shared set of them - so both panes stay in step and no row can drift out of line with its own heading.
- **The real Windows context menu**, under "More Windows options...", plus Properties. Shell extensions, Send To and the full Open With list all included, drawn as the native Win32 menu.
- **New context-menu commands**: copy the full path, file name, folder path, matched lines, the file itself or a SHA-256; open as administrator; search inside this folder; exclude this folder. All act on the whole selection.
- **Marquee selection and drag out.** Drag from an item to drop those files into Explorer or a mail client; drag from empty space to rubber-band a selection.
- **Show hidden items** and **keep folders above files** toolbar toggles, both remembered.
- **Czech and Japanese**, taking the UI to ten languages.
- **Install for all users** checkbox on the install prompt, putting KillerShell in Program Files with a Start Menu and Add/Remove Programs entry for every account. It routes through the same machine-wide `/silent` install winget, choco and RMMs already use, so UAC appears only when the box is ticked. Installing this way removes an existing per-user copy, so there is only ever one install and one uninstall entry, and your theme, accent, language and tabs are kept. Pre-ticked and locked if KillerShell is already installed machine-wide.
- WinGet submission workflow (`.github/workflows/winget-release.yml`): publishing a GitHub release submits the new version to winget-pkgs via komac, the same way KillerScan does it. The first submission still has to be made by hand with `komac new`.
- **Release date in the About card**, muted and italic beside the version, so a build's age is visible. It comes from a new `<ReleaseDate>` field in the csproj, baked into the assembly as metadata so it survives being copied around, and `release.ps1` fails the release if it does not match this version's CHANGELOG date. Older builds without the field just show the version.
- The signer's alias under the publisher in the About card: `AKA "Steve the Killer"`, shown only when the exe is signed by Stephen Riley. Unsigned builds and forks signed by anyone else do not get the line.
- `--demo` also renders the About card in its signed state (publisher, thumbprint, alias), so marketing captures taken from an unsigned local build match the released one. The values are the real certificate's, not invented.
- **App-wide accessibility zoom**: roll the wheel over the title-bar wordmark to resize the whole app, about 2% per notch between 70% and 250%, remembered across restarts. It is a `LayoutTransform`, so text reflows and re-rasterizes crisply rather than being bitmap-stretched, and the title bar and footer stay put so the wordmark never moves under the pointer. The wordmark also drags the window and double-clicks to maximize; its old link to killershell.net moved to the About card.
- **F1 opens a shortcuts card** listing every gesture in one place, translated into all ten languages. The pattern cheat-sheet is still one click away on its own button. Ctrl+Right and Ctrl+Left expand and collapse every result (skipped inside a text box so Ctrl+arrow keeps its word-jump meaning), Ctrl+Shift+F pipes the results into a new tab, Ctrl+Shift+L clears them, and Ctrl+Shift+C toggles case-sensitive matching.

### Changed

- **The results pane is its own control now** (`FilePane`). It was six hundred lines inside MainWindow.xaml, which was fine while there was one of it; the dual-pane split needs two, and two copies of a six-hundred-line pane drift apart the way the two panel-slide animations did before they were shared. The markup moved out untouched and every named control is reached through one `Pane` property, so a second pane is a layout change rather than another sweep through every file.
- F5 is Refresh rather than Run search, which is what it means everywhere else in Windows. It refreshes whatever the tab is showing: a browsed folder re-lists off disk, a search tab re-runs. Enter still runs a search, so nothing was taken away.
- Ctrl+E puts the caret in the search box, as it does in Explorer. Export moved to F9 for HTML and Shift+F9 for CSV, because F8 went to the shell - a primary feature deserved the key you can reach without looking, and export is not something you press twenty times an hour. Adding a filter moved from Ctrl+Shift+N to Shift+F7, because New Folder wanted its Explorer chord back and bare F7 belongs to the editor.
- The status bar's indicator is a real traffic light. It was green for "fine" only in the comment describing it; the code used the accent brush, so "fine" rendered as whatever accent you had picked and the dot carried no information unless something had gone wrong. There is a proper `OkBrush` in all six themes now.
- The funnel is hidden while browsing. Over a folder listing it reads as "filter these rows" and then surprises you with a new tab; over search results, which is what it was built for, it reads correctly.
- "as found" disappears from the sort list while browsing. It is the engine's discovery order, which only exists because a search streams hits in as it walks - a folder is enumerated in one pass, so there is nothing to show and name takes over.
- The search panel moved to the right edge and starts closed; the left is the folder tree's now. The rail chevron or Ctrl+Shift+S opens it, and the choice is remembered.
- Browsed folders track the disk. The active tab is watched, so a file deleted in another window disappears here too. Events are debounced, and a burst past 200 paths relists instead of patching entry by entry.
- Details view hides the location column while browsing, where it repeats the same folder on every row. Search results keep it.
- **A new tab always opens in the pane you are looking at.** A shell used to open in the *other* pane, and open the second pane if there was not one, so F8 did a different thing depending on where the focus happened to be and could rearrange the window on you. Shells, documents and folder tabs all land in the focused pane now. If you want a shell beside a folder, F11 and put it there - predictable beats tidy.
- **The tab strip stops shredding titles.** Tabs shared the bar equally however many were open, so eight in a half-width pane came out around forty pixels each - `~\D_ x`, which is not a label, it is a shape. The count is capped instead of the width now: as many tabs as fit at a readable floor stay in the strip, and a chevron at the right end lists every tab, hidden ones included, to jump straight to one. The visible run always includes the tab you are on, and each pane windows its own strip, since the two are different widths.
- Ctrl+wheel resizes the icons in list and details view too, not only the tile grid. Rows step a shorter ladder than tiles - 16px to 64px against 32px to 256px - because a row is a line of text with a marker beside it, and past 64 the icon is setting the row height rather than telling you anything. Both row views share one size, remembered separately from the tile size, and the icon is refetched at each step rather than being a stretched 32px one.
- The About card now matches KillerScan, KillerNotes and KillerPDF: the family's matte pane brush, field spacing and type sizes, EXE SHA-256 as the hash label in every language, a wrapping thumbprint and no duplicate copyright footer. The tagline reads "Fast file search for Windows. Names, contents, wildcards and filters, with no index. A GPLv3 Killer Tools utility.", with Killer Tools linking to killertools.net and GPLv3 and the product name composed in the layout rather than baked into each translation. The card's width now comes from the SHA-256 line instead of a fixed 468px, so a long tagline wraps rather than widening it.
- `release.ps1` brought up to the family standard. It was build / sign / hash / print; it now runs a preflight (default branch, clean tree, in sync with origin, tag free locally and remotely, CHANGELOG section dated), scans for vulnerable packages, checks the built FileVersion against the csproj, tries three timestamp authorities and gates on `signtool verify /pa`, rewrites the `find-landing` hero block, the verEgg footers and the README source-zip link, then tags and publishes the release with the exe, source zip and SHA256SUMS.txt. `-DryRun` skips the pushes and leaves the working tree untouched.

### Fixed

- **F7 never opened the editor.** Two branches of the same keyboard chain both claimed the key, and the one that came first - add a filter - had no modifier guard, so it swallowed every F7 and the editor's branch below it was unreachable code. Pressing F7 added a filter row while the shortcuts card, the results menu's gesture hint, the README and the how-to page all said it opened the file. The editor has the bare key now and adding a filter moved to Shift+F7, which is the pattern the shell and export keys already use.
- The focus ring came out uneven around the active tab. The ring is four elements - the pane's border, the line across the tab band, the tab's own outline and the band's two verticals - and on a first or last tab the outer side was drawn twice, by the band and by the tab. Two 1px borders at the same x is a 2px edge on a ring that is 1px everywhere else, and only sometimes: whether the tab's own outer border cleared the strip's clip depended on how the bar divided a fractional width, so it changed as you moved the split. The tab drops the side the band already owns, and the ring is 1px all the way round.
- The details column headings hung around over shell and document tabs. Whether that band showed was decided by the view mode alone, which knows nothing about what kind of tab is on screen, so switching to a terminal or an open file while in details view left a row of name / location / size / modified sort buttons floating on top of it, sorting a listing that was not there.
- "Keep folders above files" did nothing. Listings enumerated folders and then files, so the default "as found" order was already grouped and turning the toggle off changed nothing visible. One interleaved pass now, with the grouping left to the view.
- File-type icons were slightly soft, and visibly blurry once the app-wide zoom was turned up. `IconCache` asked the shell for the SMALL icon (16px) while the row draws it at 18px, so it was stretched even at 100%. It fetches the 32px icon now.
- The separator in the title-bar system menu drew as Windows' stock bright gray 3D line instead of the themed hairline. Inside a menu WPF resolves `MenuItem.SeparatorStyleKey` rather than the app's implicit `Separator` style, and that key was never registered, so every themed menu separator fell back to Aero. Registered now, as it already is in KillerScan and KillerNotes.
- The README had no GPL3 corresponding-source link. `release.ps1` rewrites that link on every release, but there was nothing for its pattern to match, so the step reported success while doing nothing and the published binary shipped with no link to its source. The Download section carries it now.
- Spanish, French and Turkish were missing every accented character, having been authored as pure ASCII ("busqueda", "Demarrer", "kullanici"). All three have been rewritten with proper text.
- `+ add group` was never translated: the key existed in `en-US.xaml` and in no other locale file, so every non-English user saw the English label. All locales sit at full key parity now.
- The in-app updater silently did nothing on a machine-wide install. Program Files is not writable by a normal user, and the update helper ran unelevated with no errorlevel check, so the copy failed and it relaunched the *old* exe with no error shown. It now checks the copy, elevates when the target needs it (one UAC prompt), opens the releases page on a genuine failure, and relaunches via Explorer so the app returns at normal integrity rather than continuing as administrator.
- A search that matched a lot of files made the window unresponsive. The engine drained its whole result queue into one dispatcher callback every 150ms, and a callback cannot be interrupted once it has started, so a broad term became one uninterruptible block of work with no slot for input. Batches are capped at 250 now, with a backlog drained by posting slices back to back, so throughput is the same and only the length of any one callback is bounded.
- The app-size readout parked itself on the status bar at any scale other than 100%, and repainted on every launch. It is transient now: each wheel notch shows the percentage and restarts a five second timer. A scale restored at startup applies silently, and rolling back to exactly 100% clears it at once.
- Sorting could stall the window on a search that returned a lot of hits. The sort lived on the collection view, so every arriving result was a binary search plus an insert into the middle of the list, and tens of thousands of them worked out to roughly a billion element moves on the UI thread. The sort is suspended for the length of a run and applied once at the end; results stream in discovery order while the search is live, and changing the sort mid-run reorders on completion.

---

## Previously released as KillerFind

KillerShell 1.0.0 is the release that would have been KillerFind 2.0.0; its changes are listed above. Everything below shipped under the old name and is kept for provenance - the GPLv3 corresponding source for each of these is still on the [KillerFind releases page](https://github.com/SteveTheKiller/KillerFind/releases).

## KillerFind 1.0.0 - 2026-07-04

### Added

- Tabs: each tab is a full independent search (folder, terms, filters, results); drag to reorder, optionally remembered across restarts.
- Filters: extension / date modified / size rows, AND-ed with the search terms.
- Search within results: pipe one search's results into a new tab and drill deeper (funnel button or tab right-click).
- Ctrl+F quick filter over results, plus in-app sorting by name / location / size / modified.
- CSV export alongside the HTML report; the report gained the six-theme + accent switcher and sortable columns.
- Explorer-style folder picker: quick places, list / icons / details views, sortable columns, remembers size and placement.
- Per-user installer with PORTABLE badge, plus `/silent` (machine-wide) and `/uninstall`.
- Smart Esc: closes popups, stops a running search, then offers to quit (choice can be remembered).
- Pattern cheat-sheet card; plain-text patterns now just work (`log` matches `*log*`).
- UI in 8 languages (en, es, de, fr, tr, zh-CN, zh-TW, bn).
- `--demo` mode with fabricated results for screenshots. You think I'm gonna let you see my **real** files?

### Changed

- Reskin to the shared KillerUI "Grunge" theme: custom chrome, multi-theme switcher with Dark/Blue default, film grain, typewriter wordmark, and a UI refresh throughout (real file icons, collapsed-by-default results, themed dialogs and menus).
- Multicore search engine: the scan parallelizes across cores with precompiled patterns; the window stays responsive mid-search.
- Searching with no folder selected opens the folder picker instead of an error.

### Fixed

- Name terms without wildcards now match as contains instead of silently matching nothing.

## KillerFind 0.1.1 - 2026-05-04

### Added

- Code signing on the release binary (Certum).
- `find-landing` marketing site.

## KillerFind 0.1.0 - 2026-04-26

### Added

- Initial release. Fast file search for Windows with no indexing:
  - Filename search with wildcard patterns (`*.log`, `report_*.xlsx`).
  - Content search that streams files line by line without loading them into RAM, skipping likely-binary files (null byte in the first 4 KB).
  - Multiple search terms in a single pass, each independently tracked.
  - Include / exclude filters with semicolon-separated patterns (`*.txt;*.log`, `bin;obj;*.min.js`).
  - Case-sensitive toggle.
  - Real-time streaming results (batched every ~150ms) with matched line numbers; click a result to open the file or reveal it in Explorer.
  - HTML export of results.
  - Dark terminal-style UI, single portable exe, no installer.
- Targets .NET Framework 4.8 (x64). GPL-3.0 licensed.

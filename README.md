# OpenDisplayHop

A small tray switch for Windows that moves one screen between two computers. It is made for budget portable monitors and other cheap displays that have no KVM, no input button worth using, and ignore the usual switch commands.

![The switch](assets/switch.png)

## Who it is for

- **Budget portable monitors** that stay on one cable and never show the other computer.
- **Screens that say "OK" to switch commands (DDC/CI) and then do nothing.** OpenDisplayHop does not depend on those commands.
- **Raspberry Pi builds, IoT panels and driver boards** that share one screen with a Windows PC.
- **Phones and tablets used as displays**, if you have a command that connects and disconnects them. See [Your own commands](#your-own-commands).

## How it works

Many displays move to their other input when the current one goes quiet. OpenDisplayHop uses that:

1. The computer that has the screen stops its picture on it. Nothing goes to sleep, and programs keep running.
2. The display notices, and moves to its other cable.
3. When the screen comes back, its size and position are restored.

If a computer has no other screen, its signal is paused for a few seconds instead.

**Your display must change inputs by itself when a cable goes quiet.** To check, put the computer that has the screen to sleep. If the other one appears, OpenDisplayHop should work.

## Install

Needs Windows 10 or 11, 64-bit. No administrator rights. Run this in PowerShell on each Windows computer:

```powershell
irm https://raw.githubusercontent.com/cloudserv01/opendisplayhop/main/install.ps1 | iex
```

It builds the program on your computer with the compiler that comes with Windows.

## Use it

- **Click the tray icon** to pop up the switch, then click the switch. It hides again by itself.
- **Right-click** for brightness, themes, size, the shared monitor, and starting with Windows.
- Windows may hide new icons under the **^** arrow. Drag the icon out to keep it visible.

Set it up once per computer:

```powershell
$app = "$env:LOCALAPPDATA\OpenDisplayHop\OpenDisplayHop.exe"
& $app set side=a namea=Laptop nameb=Desktop    # on the first computer
& $app set side=b namea=Laptop nameb=Desktop    # on the second computer
```

The left side and first color belong to computer A, the right side and second color to computer B.

If the wrong screen is picked, choose the right one under **Shared monitor**. A display can report a different ID on each of its ports, so you can tick more than one.

## Brightness

Change the brightness of the shared screen while this computer has it:

- **Click** the tray icon and drag the slider under the switch.
- **Right-click** the tray icon and pick a level under **Brightness**.
- **Scroll the mouse wheel** over the switch, 5% per step.
- **From a command:**

```powershell
(& $app brightness | Out-String).Trim()   # prints the current percent
& $app brightness 40                      # sets it, 0 to 100
```

The exit code is 0 if it worked, 1 if the screen is not here or did not answer, and 2 for a wrong number.

This uses DDC/CI over the display cable, so the screen must support it. If it does not, the slider is hidden, the menu item is gray, and switching still works. There is no power-off button: the monitor this was built on accepts that command and ignores it.

## Themes

Twelve themes, or pick your own two colors.

![Themes](assets/themes.png)

## Your own commands

A computer can always hand the screen over. To pull it back from the other computer, that computer has to let go. OpenDisplayHop opens no network connections, so you choose how to ask. Both settings are optional:

| Setting | When it runs |
| --- | --- |
| `helper` | You click the switch while the other computer has the screen. For example, a script that signs in to the other computer and pauses its signal. |
| `send` | You click the switch while this computer has the screen. It replaces the built-in method, for example for a phone display app or a Raspberry Pi script. |

```powershell
& $app set "helper=C:\scripts\ask-other-pc.cmd"
```

Without a `helper`, click the switch on the computer that has the screen.

## Good to know

- Moving the mouse on a computer with a paused signal turns it back on. If that happens too early, the display may not move. Try again.
- If the other computer is off or asleep, the picture comes back by itself after about 15 seconds.
- On a computer with only the shared screen, the switch cannot tell where the display is showing, so it always shows itself as active.
- Settings are in `%APPDATA%\OpenDisplayHop\settings.ini`.

## Remove

```powershell
& "$env:LOCALAPPDATA\OpenDisplayHop\uninstall.ps1"
```

## License

[MIT](LICENSE)

# TV Game Mode

A small Windows app that makes games open on your TV, with sound, only while you want them to.

Open it and your TV becomes the main display and sound output. Close it and your PC monitor and speakers go back to how they were.

## The problem it solves

When a TV is connected to a PC by HDMI, most games still open on the PC monitor, because they use whichever display Windows calls "main". The usual workarounds each have a catch:

- **Changing the main display by hand** means going into Windows settings before and after every session.
- **Win + Shift + Arrow** often doesn't work on fullscreen games.
- **Choosing a monitor in the game** is only possible in some games.
- **"Second screen only"** turns your PC monitor off.

TV Game Mode makes the TV the main display for as long as the app is open, so games that follow the main display open there. Your PC monitor stays on.

## What it does

**When you open it**
- Makes the TV the main display. If the TV is connected but not in use, it extends the desktop to it first.
- Switches the sound to the TV.
- Shows a small TV icon near the clock. There are no pop-up notifications.

**When you close it**
- Puts your previous display layout back.
- Switches the sound back to your PC device, even if Windows had already moved it to the TV when you plugged it in.
- Exits completely, with nothing left running.

**Other details**
- It never starts with Windows. It only runs when you open it.
- The display change is temporary and isn't saved as your Windows layout.
- If the app is force-closed, a second, sleeping copy puts everything back and then exits. This is why Task Manager shows two entries.
- If the TV is disconnected, the app is designed to turn itself off.
- It has no network code and doesn't need administrator rights.

## How to use it

1. Connect the TV by HDMI and turn it on.
2. Open **TV Game Mode.exe**.
3. Start your game from any launcher.
4. When you're done, right-click the TV icon near the clock and choose **Turn off and go back to PC monitor**.

Open the app before the game. It doesn't move games that are already running.

**To choose which PC sound device it returns to:** while the app is closed, select that device in Windows. The app remembers it in `pc-audio.txt`, next to the exe.

## Build it yourself

Download the source and double-click `build.cmd`. It uses the C# compiler that comes with the .NET Framework on 64-bit Windows, so there's nothing to install.

## Limitations

- Games with their own monitor setting may ignore the main display.
- While the app is on, the main taskbar and new windows may also appear on the TV.
- Call and voice chat audio moves to the TV too. The microphone isn't changed.
- With more than two displays, it picks an HDMI display that isn't the main one.
- Windows has no official way for apps to change the default sound device, so this uses an undocumented interface that a future Windows update could break.
- It has only been tested on one 64-bit Windows 10 PC with one HDMI TV.

## Files

| File | Purpose |
|---|---|
| `TvGameMode.cs` | Display switching, tray icon and force-close recovery |
| `TvAudio.cs` | Sound switching |
| `build.cmd` | Builds the app |

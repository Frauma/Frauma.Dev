# Frauma.Dev
Unity development tools such as in-game profiler and dev console

- **Runtime profiler** (`RuntimeProfiler`): FPS, VRAM and RAM readouts with graphs, top left of the screen. Add the component to a GameObject, or type `/profiler` in the console.
- **Dev console** (`DevConsole`): a Minecraft style command line. It creates itself in the Editor and in development builds, no scene setup needed.

## Requirements
- Unity 6.6 or newer (`[AutoStaticsCleanup]`). Developed on 6000.7.0f1.
- Input System package (`com.unity.inputsystem`), with Active Input Handling set to Input System Package or Both.

## Install
```
git submodule add https://github.com/Frauma/Frauma.Dev.git Assets/Frauma.Dev
```
Code in an assembly definition needs a reference to `Frauma.Dev.Runtime`.

## Console
| Key | Action |
| --- | --- |
| `` ` `` (the key left of 1, on any layout) | Open or close |
| Enter | Run and close |
| Escape | Close |
| Tab | Complete, press again for the next match |
| Up / Down | History |

Built in: `help [command]`, `clear`, `profiler [on|off]`, `timescale <value>`, `scene <name>`, `tp <object> <x> <y> <z>`, `quit`. Quote names with spaces: `/tp "Big Box" 0 1 0`.

### Add a command
Put `[DevCommand]` on a static method:

```csharp
using Frauma.Dev;

static class CheatCommands {
	[DevCommand("give", "Gives an item")]
	static string Give(string item, int count = 1) {
		return $"Gave {count} {item}";
	}
}
```

Parameters can be `string`, `int`, `float`, `bool` (`on`/`off` or `true`/`false`) or an enum, and are optional when they have a default value. A returned string is printed; `DevConsole.Log` prints more lines.

### Block game input while typing
Check `DevConsole.IsOpen` where you poll input, or disable your actions. Enable them again in `LateUpdate`, so the key that closed the console isn't read by the game:

```csharp
void OnEnable() => DevConsole.OnToggled += OnConsoleToggled;
void OnDisable() => DevConsole.OnToggled -= OnConsoleToggled;

void OnConsoleToggled(bool open) {
	if (open) actions.Disable();
}

void LateUpdate() {
	if (!DevConsole.IsOpen && !actions.enabled) actions.Enable();
}
```

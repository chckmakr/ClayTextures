# Clay Textures

A Gorilla Tag PC mod that turns gorilla fur and tag textures into big flat blocks, and stops lava from moving. Only you see the change.

![Before and after, for fur and lava](preview.png)

## Install

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) for Gorilla Tag on PC.
2. Download `ClayTextures.dll` from [Releases](../../releases/latest) and put it in `Gorilla Tag\BepInEx\plugins`.
3. Start the game.

## Build it yourself

```powershell
dotnet build -c Release -o build
```

If your game isn't in the default Steam folder, add `-p:GamePath="your folder"`.

## Settings

Edit `BepInEx\config\cole.claytextures.cfg` after the first run, then restart the game.

| Setting | Default | What it does |
|---|---|---|
| `FurResolution` | 32 | Size of the fur texture in pixels. Lower is blockier. |
| `GlowResolution` | 16 | Size of glowing textures such as lava. |

Fan-made. Not affiliated with or endorsed by Another Axiom.

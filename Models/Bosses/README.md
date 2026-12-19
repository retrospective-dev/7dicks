# Boss models

One folder per boss, named exactly as below:

| Folder name | Boss | Default zombie it replaces |
|---|---|---|
| Butcher | The Butcher | Wight |
| RiotWarden | Riot Warden | Fat Cop |
| Detonator | The Detonator | Demolisher |
| IronSergeant | Iron Sergeant | Soldier |
| Abomination | The Abomination | Mutated |
| Widowmaker | Widowmaker | Spider |
| RoadKing | Road King | Biker |
| PatientZero | Patient Zero | Lab zombie |

## What to put in the folder

**Best: a ready-made game bundle**
- `butcher.unity3d` (built in the Unity version that matches the game)
- a `notes.txt` with the prefab name inside the bundle, if you know it

**Or: the raw model** (someone has to convert it in Unity before it works in-game)
- `butcher.fbx`: must be rigged, ideally a standard humanoid skeleton so it can use the game's zombie animations
- texture images (`.png` / `.jpg`) if they aren't built into the .fbx

Bosses without a folder keep their default zombie look.

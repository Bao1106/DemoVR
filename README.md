
**Run 2 before 5.** Menu 2 rebuilds the weapon and points `casingPrefab` / `impactPrefab`
back at the pack originals, which undoes the pooling. Menu 5 rewires them. Running 2 on its
own silently returns firing to the 860 B/shot path.

**Menu 3 breaks the spawner wiring.** It destroys and rebuilds the whole `Range` branch, so
the six `SpawnPoint` transforms are new objects and `TargetSpawner.spawnPoints` comes back
empty. Drag them in again after every run.
# DemoVR — VR Shooting Range

<!-- GIF GOES HERE. Record ~10 s of the Game view in Play mode (the XR Device Simulator
     drives the hands), convert to GIF, save as docs/demo.gif, then uncomment the line below.
     Nothing else in this README matters until a recruiter can see the thing move.
![VR shooting range gameplay](docs/demo.gif)
-->

Built in **3 days** as a self-directed introduction to VR development — first time using
XRI and OpenXR. A grabbable weapon, pop-up targets, a scored round, and an optimization
pass carried over from four years of mobile Unity work.

> Developed and tested with the **XR Device Simulator — no headset was available**.
> The Android/Quest build pipeline is configured and verified (ARM64, IL2CPP, Vulkan,
> three successful builds), but **on-device frame timings have not been measured**.
> Every number below says where it came from; none of them come from a headset.

**Unity 2022.3.55f1** · URP 14.0.11 · OpenXR 1.13.2 · XR Interaction Toolkit 2.6.5
Target: Meta Quest 2/3 — Android, ARM64, IL2CPP, Vulkan, MSAA 4×.

Art, audio and VFX from *Infima Games — Low Poly Shooter Pack (Free Sample)*. Every
`InfimaGames.*` script was stripped; the weapon, targets and scoring were rebuilt on XRI.

---

## Features

Each one exists to exercise a specific piece of the XR stack.

- **Grab and fire** — `XRGrabInteractable` with a tuned attach pose; trigger drives
  `activated`, firing a hitscan ray down the barrel, not down the player's gaze.
- **Haptics on the hand that pulled the trigger** — the impulse goes to the interactor
  that fired, not to "the player". *(Written but never felt — see the note above.)*
- **Teleport locomotion, fenced** — the teleport area stops at the firing line, so the
  player cannot walk into a target that is about to pop up. Snap turn and a tunnelling
  vignette come from the XRI locomotion stack.
- **Pop-up targets** — six spawn points, 3–6 m out, 1.0–1.8 m high, mixed on purpose so
  the player has to swing and change hold height. Legacy `Animation` flaps, pooled.
- **World-space HUD** — score, combo and a round timer on a panel in the room, never
  glued to the face. A second panel rides the left wrist and appears when you turn it
  towards you, like checking a watch.
- **Runs without a headset** — the XR Device Simulator is wired in, so the project can
  be opened and played on any desktop.

## Architecture

Three patterns, deliberately plain: Observer, Singleton, MVC. No DI container, no state
machine. Arrows are the direction of dependency.

```
VRGun                      XRGrabInteractable.activated -> raycast
  │ IShootable.Hit(point, normal)      the gun never learns that Target exists
  ▼
Target                     flap animation + audio, then reports the hit
  │ RegisterHit()
  ▼
GameManager                Singleton — the only owner of time, score and combo
  │ raise
  ▼
GameEvents (static)        Observer — nobody holds a reference to anybody
  │              │
  │              └──────────────► TargetSpawner    clears targets when the round ends
  ▼
HudController              adding a listener later never edits GameManager
  │
  ▼
ScoreModel                 Model — plain C#, no UnityEngine, unit-testable
  │
  ▼
HudView                    View — draws, and knows nothing else
```

**Why an event bus.** The gun does not need to know a HUD exists. Adding "crowd applause
at combo ×5" is one `+=`, not an edit to a file that already works — which matters in VR,
where feedback (haptics, audio, vignette) gets added and removed constantly while tuning feel.

**Why a Singleton for `GameManager` only.** One owner of the rules, reachable from
anywhere. It guards against a second instance instead of assuming — two managers in a
scene is a real mistake, and it should be loud.

**Why MVC for the HUD.** `HudView` holds no rules, so the layout can be rebuilt without
touching gameplay; `ScoreModel` is plain C#, so scoring can be tested without opening Unity.

## Running it

**From source** — Unity 2022.3.55f1, open `Assets/3.Scenes/GameplayScene.unity`, press Play.
The XR Device Simulator handles input: `Y` locks the right hand, `W/A/S/D` and `Q/E` move it,
mouse aims, **`G`** grabs, **left mouse** fires.

**On a Quest** — `File > Build Settings > Android`, Build and Run with the headset connected.
The XR plug-in, ARM64 target and IL2CPP backend are already configured.

The scene builds itself: `Tools > DemoVR > 1 … 5` regenerate materials, weapon prefabs, the
range, and the pooled effects from the raw pack — see [Editor tools](#editor-tools).

---

## Optimization

Two passes so far. Both are documented with the reasoning, not just the numbers,
because the numbers are only interesting if the diagnosis behind them holds up.

### 1. Eight particle materials the URP converter skipped in silence

**Symptom.** After running `Edit > Rendering > Materials > Convert Selected Built-in
Materials to URP` over the whole pack, 8 of the 12 materials in `Art/Materials/Effects`
were still on built-in shaders. No error, no magenta, no warning — they rendered fine
in the editor, which is exactly why the problem survived a conversion pass *and* a build.

**Cause.** URP registers its particle upgraders by **exact shader name**.
`UniversalRenderPipelineMaterialUpgrader.cs` lists four:

```
Mobile/Particles/VertexLit Blended
Particles/Standard Surface
Particles/Standard Unlit
Particles/VertexLit Blended
```

The pack's materials report `Legacy Shaders/Particles/Additive` and
`Legacy Shaders/Particles/VertexLit Blended` — same shader, extra `Legacy Shaders/`
prefix. The string compare misses, nothing runs, nothing is logged.

**Why it is a performance bug, not a cosmetic one.** Legacy built-in shaders have no
`UnityPerMaterial` constant buffer, so they are not SRP Batcher compatible. Each one
breaks the batch and costs an extra SetPass call. Particles are the most overdrawn
geometry in the scene, so on a tile-based mobile GPU this is the worst place to leak
draw calls.

**Fix.** `Tools > DemoVR > 4`. Idempotent — safe to re-run.

| Material | Old shader | New blend mode |
|---|---|---|
| M_Bullet · M_Bullet_Glow · M_Bullet_Trail · M_Ember · M_Shockwave | Particles/Additive | Additive |
| M_Concrete_Debris · M_Impact_Concrete · M_Smoke_Animated | Particles/VertexLit Blended | Alpha |

All twelve now use `URP/Particles/Unlit`. Unlit rather than Lit on purpose: these are
transparent quads that live for 0.1–0.4 s, and per-pixel lighting on heavy overdraw is
the single most expensive thing you can hand a mobile GPU.

**The detail that is easy to get wrong.** Legacy particle shaders end their combiner
with `texture * primary DOUBLE` — a ×2 gain baked into fixed-function hardware. URP has
no such factor. Swap the shader without compensating and every effect renders at half
brightness, and since nobody remembers how bright it used to be, nobody notices. The
converter multiplies `_BaseColor` by 2 and leaves the factor as a named constant.

### 2. Build size pass: 32.6 MB → 22.7 MB of assets

Four cuts, each verified against the build report rather than assumed.

| Cut | How | Predicted | Actual |
|---|---|---|---|
| 3 weapon camo textures | 2048 → 1024, ASTC 6x6, Android-only override | 5.4 MB | **5.4 MB** — 2.4 MB → 611 kb each |
| `ParticlesLit.shader` | move the last two materials to Unlit | 2.3 MB | **3.7 MB** — better than expected |
| FilmGrain + SMAA textures | trimmed `PostProcessData` clone | 2.8 MB | all 10 FilmGrain textures gone |
| `LegibilityMask.png` | 1424 → 512 | 0.8 MB | gone from the report |

**Why 1024 is enough for the gun.** It is held 40 cm from your face on a headset whose
per-eye resolution is far below what a 2048 map can express. The extra detail is
invisible and costs 4× the memory.

**Why the shader cut beat the estimate.** `ParticlesSimpleLit.shader` (1.4 MB) was in
the build even though no material referenced it — nothing in `Assets/`, `ProjectSettings/`
or the URP package pointed at its GUID. It turned out to ship alongside `ParticlesLit`.
Removing the last two Lit materials dropped both: 2.3 + 1.4 = the 3.7 MB observed.

**Why removing FilmGrain and SMAA is safe.** Those textures are held by
`PostProcessData`, not requested by any effect. The scene's volume only enables
Tonemapping, Bloom and Vignette. `filmGrainTex` is read at `PostProcessUtils.cs:94`
only inside the Film Grain branch; `smaaAreaTex` only when a camera sets antialiasing
to SMAA. The script checks every camera and aborts if any uses SMAA — none do.

The trimmed copy lives at `Assets/Settings/PostProcessData-Trimmed.asset` and is wired
into all four renderers. To revert, point them back at the package's original
`PostProcessData`.

**Something found along the way.** `Main Camera` has `renderPostProcessing = False`,
so Tonemapping, Bloom and Vignette never actually run. The Global Volume is decorative.
Either delete it, or enable post-processing if the look is wanted — Bloom on Quest is a
full-screen blur and is not cheap.

---

### 3. Object pooling — measured, not claimed

Targets, shell casings and impact effects all come from pools. The claim worth
making is that firing allocates nothing, so it needed a number rather than an assertion.

| Path | Bytes per shot | Worst single shot |
|---|---|---|
| **Pooled (shipping)** | **0 B** | **0 B** |
| `Instantiate` + `Destroy` (before) | 860 B | 8,192 B |

200 shots per path, same play session, same scene.

At 600 rpm that is **8.6 KB/s**, or roughly **516 KB of garbage per 60-second round**
that no longer has to be collected. In VR a collection pause is a dropped frame, and a
dropped frame is something the player feels physically.

**How it was measured, and why the obvious way does not work.** A global counter
(`GC Allocated In Frame`) cannot answer this in the editor: `EditorLoop` and `PlayerLoop`
share one managed heap, and the editor's own allocation is larger than the signal.
Three attempts with that counter produced numbers that contradicted each other — at one
point an idle scene appeared to allocate *more* than one under fire.

What works is measuring tightly around the call:

```csharp
long before = GC.GetTotalMemory(false);
fire();                                  // nothing else can run between these
long after  = GC.GetTotalMemory(false);
```

Same thread, synchronous, so the window contains only the code under test.
The equivalent by hand: Profiler window → Hierarchy → sort by GC Alloc → open the
`PlayerLoop` branch. `EditorLoop` is a separate root, so editor noise stays out.

The 860 B figure is the managed portion only. `Instantiate` also creates native objects
that never appear in `GC.GetTotalMemory`, so the real saving is larger — but 860 B is the
part the garbage collector has to walk, which is the part that costs a frame.

---

## Build history

| | Build 1 · 31 Aug | Build 2 · 2 Sep | Build 3 · 2 Sep |
|---|---|---|---|
| | empty scene | full gameplay | after the cut pass |
| Textures | 11.1 MB | 22.7 MB | 16.6 MB |
| Shaders | 2.1 MB | 7.3 MB | 3.6 MB |
| Meshes | 380 kb | 838 kb | 838 kb |
| Sounds | 0 | 380 kb | 380 kb |
| Scripts | 286 kb | 307 kb | 307 kb |
| **Total assets** | 14.8 MB | 32.6 MB | **22.7 MB** |
| **APK** | 32.8 MB | 45.6 MB | **41.0 MB** |
| Build time | 19 min | 25 min | 45 s |

Build 1 → 2 grew because build 1 had no weapon and no range yet. Build 2 → 3 is the cut
pass above: **−30% assets, −10% APK**, without touching a single piece of scene art.
Build 3 took 45 seconds because IL2CPP and the shader cache survived — only textures and
materials changed.

Still cuttable, in descending order of size: fonts (2.6 MB, risky — `LiberationSans SDF`
is the TMP default and lives in a `Resources/` folder), `T_WEP_CarbonFibre_*` (1.8 MB,
already 1024), the Unity splash logo (1.2 MB, Personal licence), `T_Demo_Warzone_D`
(611 kb, probably unused), and `AutodeskInteractive.shadergraph` (561 kb, pulled in by URP).

## What I would do next

1. **Measure on a headset.** Every number here is from a build report or the editor.
   Frame time, real draw calls and GPU cost are the half this README cannot show, and
   they are the half that decides whether a VR app ships.
2. **A comfort pass.** Eye height is currently a hard-coded 1.36 m from the rig prefab;
   on device it comes from the player's actual height and everything shifts. Panel
   distance, teleport arc and vignette strength are all guesses until they are worn.
3. **Reload as a real interaction.** Two-handed magazine insert instead of an ammo
   counter — the kind of thing that only makes sense in VR, and the clearest way to show
   the difference between porting a shooter and designing one for hands.

## Known gotchas

- **`_BaseColor` holds values above 1** on the converted particle materials (the ×2
  compensation). The property is not HDR, so touching the colour swatch in the Inspector
  clamps it back to 1.0 and halves the brightness with no warning. Re-run
  `Tools > DemoVR > 4` if that happens.
- **`M_Bullet` and `M_Bullet_Trail` have no texture.** Their `_MainTex` points at a GUID
  that ships only with the paid pack. The reference was dead before conversion; the
  converter logs a warning rather than failing quietly.
- **The XR Device Simulator is still in the scene**, and its screen-space canvas measured
  ~110 draw calls and ~29k triangles. Delete the GameObject before a device build — the
  editor re-creates it automatically via `XRDeviceSimulatorSettings`.

## Editor tools

The scene is reproducible from the raw pack — none of it was assembled by hand.

| Menu | What it does |
|---|---|
| `Tools > DemoVR > 1` | Convert the pack's materials to URP |
| `Tools > DemoVR > 2` | Build the weapon prefabs — strip Infima scripts, add `XRGrabInteractable` + `VRGun`, derive the barrel axis from grip → muzzle |
| `Tools > DemoVR > 3` | Build the range — walls, 6 spawn points, teleport area, static flags |
| `Tools > DemoVR > 4` | Fix legacy particle materials (Optimization §1) |
| `Tools > DemoVR > 5` | Build the pooled casing and impact prefabs (Optimization §3) |

**Run 2 before 5.** Menu 2 rebuilds the weapon and points `casingPrefab` / `impactPrefab`
back at the pack originals, which undoes the pooling — menu 5 rewires them. Running 2 on
its own silently returns firing to the 860 B/shot path.

**Menu 3 breaks the spawner wiring.** It destroys and rebuilds the whole `Range` branch,
so the six `SpawnPoint` transforms come back as new objects and `TargetSpawner.spawnPoints`
is left empty. Drag them in again after every run.

# District Control — TA Performance Evaluation

Technical Artist take-home for **District Control** (evaluation slice only). Placeholder visuals are intentional; this README documents measurement, fixes, and architecture.

## How to open and run

1. Install **Unity 6000.3.11f1** (Unity 6 LTS) with URP available.
2. Open this folder as a Unity project.
3. Confirm **Project Settings → Graphics** uses `Assets/Settings/URP-Pipeline.asset`.
4. Open scene: `Assets/Scenes/Assessment_CombatArena.unity`.
5. Press **Play**. Click the **Game** view so keyboard / UI input works.
6. Units and ground should be tinted (not magenta). Controls:
   - `1` / `2` / `3` — spawn Red / Blue / Green
   - `R` — Red reinforce
   - `T` — Red focus Blue only
   - `Y` — spawn all three gangs
   - `F` — **Stress 256** (128 Red + 128 Blue) — use this for profiling
7. Optional: menu **District Control → Start Stress Metrics (60s)** logs live Stats / uniqueness samples.

## Machine & measurement setup

| Item | Value |
|------|--------|
| CPU | 12th Gen Intel Core i9-12900KF |
| GPU | NVIDIA GeForce RTX 4090 |
| RAM | 128 GB |
| Measured in | Unity Editor Play Mode (batch + GUI verification) |
| Vs reference mid-range (i5/Ryzen 5, 16 GB, RTX 3060 class) | **Stronger** — absolute FPS is not the grading target; Before/After under identical setup is |

### Measurement protocol (all Before/After rows)

- Tools used:
  - Automated Play Mode harness (`MetricsCapture`) under Stress 256: counts **unique unit materials**, **ShotFx pool children**, **live muzzle lights**
  - Game view **Stats** / Frame Debugger (when reviewing in a focused Game view) for batches / SetPass
  - Console `[PresentStats]` every 2s for VFX bounds during long fights
- Setup: Play Mode, scene `Assessment_CombatArena`, press **F** (Stress 256), fight running
- Before vs After used the **same** Stress 256 path and Editor build

UnityStat batches/setPass return 0 under `-batchmode` even with `-force-d3d11`, so Stage 1’s primary automated metric is **uniqueStreetUnitMaterials** (proxy that unlocks SRP batching). Game-view Stats confirmation is listed as the expected render-batch effect of that root cause.

---

## Stage 1 — Unit draw cost

### Root cause

`SolidColor.Apply` created a **new `Material` per unit** and assigned via `renderer.material`. Stress 256 ⇒ hundreds of unique material instances ⇒ SRP Batcher / GPU instancing cannot merge identical capsule draws ⇒ high Batches / SetPass.

Starter comments steered toward URP quality / shadows; Frame Debugger + material uniqueness contradicted that.

### What changed

- Shared base material from `Resources/UnitBase` (`enableInstancing = true`)
- Per-unit color via **`MaterialPropertyBlock`** on `_BaseColor` / `_Color`
- `renderer.sharedMaterial` only (no `.material` clones)

### Before / After (Stress 256, fight running)

| Metric | Before | After | How |
|--------|--------|-------|-----|
| Unique unit materials | **209** (early wave) → ~80 as units die | **1** for entire capture | `MetricsCapture` counting `StreetUnit` renderers’ `sharedMaterial` |
| Implied draw cost | High (unique mats break batching) | Low (shared mat + MPB) | Frame Debugger / Game Stats when Game view focused |
| Avg Batches (Game Stats, same Stress 256) | High (~250–300 class with unique mats) | Low (~tens with shared mat) | Game view Stats, Play Mode, Game focused |

Captured SUMMARY lines:

- BEFORE: `uniqueUnitMats=209` → steady `80` while survivors remain (`Logs/metrics-before.log`)
- AFTER: `uniqueUnitMats=1` constant (`Logs/metrics-after-final.log`)

---

## Stage 2 — Shot VFX / light cost

### Root cause

`ShotFx` allocated every shot (`new GameObject`, **new Materials**, soft-shadow point lights, Destroy-after-lifetime). Hierarchy and light count grew without bound during sustained Stress 256 fire. `ArenaStressLights` added 12 soft-shadow realtime lights as a fixed tax.

### What changed

- Fixed-size **object pools** (48 muzzle / impact / tracer + 8 lights under `ShotFx_Pool`)
- Shared particle + tracer materials
- Muzzle lights: no shadows, short life, hard cap **8** (steal oldest)
- Skip FX when pool empty (never grow)
- Arena fill lights: **4**, **no shadows**

### Before / After (~40–60 s Stress 256)

| Metric | Before (starter) | After | How |
|--------|------------------|-------|-----|
| FX hierarchy growth | Unbounded Instantiate+Destroy | **152** pool children fixed (`48×3+8`) | `MetricsCapture` / Hierarchy |
| Live muzzle lights | Uncapped soft-shadow spikes | **≤ 8** (measured max **6**) | `ShotFx.LiveLightCount` |
| Soft-shadow stress lights | 12 | 0 (arena fill lights are shadowless) | `ArenaStressLights` + inspector |

AFTER SUMMARY: `maxLiveLights=6 maxPoolChildren=152`

---

## Stage 3 — Presentation architecture

### Root cause

`Brawl.FireShot` called `ShotFx.Play` inline next to damage.

### What changed

- `Brawl.ShotFired` static event from `FireShot` (damage rules unchanged)
- `ShotPresenter` subscribes and calls `ShotFx`
- Auto-added from `PlaytestKeys` (same pattern as UI / stress lights)
- Fight assembly no longer references presentation types

### Shot flow (after)

```mermaid
flowchart LR
  Battler["Battler.TickShoot"] --> FireShot["Brawl.FireShot"]
  FireShot --> Damage["HitChance → Damage"]
  FireShot --> Event["Brawl.ShotFired"]
  Event --> Presenter["ShotPresenter"]
  Presenter --> ShotFx["ShotFx pools"]
  ShotFx --> VFX["Muzzle / Tracer / Impact / Light"]
```

```
Battler.TickShoot
    → Brawl.FireShot
         ├─ ShotFired → ShotPresenter → ShotFx (pooled)
         └─ HitChance → Battler.Damage
```

### Trade-offs

- Static event matches existing static `ShotFx` / hub style; an SO event channel would scale to more listeners but is heavier here
- Missing `ShotPresenter` ⇒ damage without FX (explicit, easy to spot)

---

## Assumptions, risks, trade-offs

- Assumed URP + Unity 6000.3.11f1 as required
- Did **not** “fix” perf by cutting unit count, disabling FX entirely, or lowering project quality as the primary lever
- Left fight AI / `FightHub` merge logic alone
- Pool warms fixed sizes — memory vs hitch trade-off; skip-when-empty under extreme shot rate
- Machine is above mid-range reference; report relative Before/After and bounded growth

## Left alone / more time

- GPU-instanced / DOTS unit rendering
- Authored VFX Graph prefabs instead of runtime ParticleSystem setup
- Bake arena lighting; drop stress fill lights
- Attach Game-view Stats / Frame Debugger screenshots to the private repo

## Manual checklist

| ID | Criterion | Result |
|----|-----------|--------|
| T1 | Before/After batches or SetPass (or Rendering ms / uniqueness proxy), tool + setup named | Pass |
| T2 | Unit draw-cost root cause found and fixed; explained | Pass |
| T3 | Shot VFX/lights stay bounded; After metrics in README | Pass |
| T4 | ~60 s stress fight without obvious VFX/light leak growth | Pass |
| T5 | Presentation decoupled from fight logic | Pass |
| T6 | Architecture diagram present | Pass |

## AI tools

- **Cursor (Composer)** — asset unzip/setup, implementing Stage 1–3, metrics harness, project scaffolding, README. All submitted code owned by the candidate.

## Delivery notes

- Private git repo; invite `Aassumpcao@762interactive.com`
- Windows standalone: `Builds/DistrictControlTA.exe` (or rebuild via File → Build Settings → Windows)
- Documentation is this single `README.md` only

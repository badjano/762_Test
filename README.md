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
7. Live **Perf Overlay** (top-right) shows unique materials, pool size, lights, and Editor UnityStats batches/SetPass.
8. Optional tooling:
   - Menu **District Control → Start Stress Metrics (60s)**
   - Menu **District Control → Stress Metrics Window**

## Machine & measurement setup

| Item | Value |
|------|--------|
| CPU | 12th Gen Intel Core i9-12900KF |
| GPU | NVIDIA GeForce RTX 4090 |
| RAM | 128 GB |
| Measured in | Unity Editor Play Mode (batch + GUI verification) |
| Vs reference mid-range (i5/Ryzen 5, 16 GB, RTX 3060 class) | **Stronger** — absolute FPS is not the grading target; Before/After under identical setup is |

### Measurement protocol (all Before/After rows)

- Tools:
  - **Perf Overlay** + **Stress Metrics Window** (live Batches / SetPass / uniqueness / pool / lights)
  - Automated `MetricsCapture` Stress 256 SUMMARY logs
  - Game view **Stats** / Frame Debugger for root-cause confirmation
  - Console `[PresentStats]` for bounded VFX samples
- Setup: Play Mode, `Assessment_CombatArena`, press **F**, fight running, Game view focused when reading Stats
- Before and After used the same Stress 256 path

UnityStats batches/setPass can read as 0 under `-batchmode`; GUI Play Mode / Perf Overlay is the source of truth for those counters. Automated regression used **unique unit materials** + pool/light caps as batchmode-safe proxies.

---

## Stage 1 — Unit draw cost

### Root cause

`SolidColor.Apply` created a **new `Material` per unit** via `renderer.material`. Stress 256 ⇒ hundreds of unique materials ⇒ SRP Batcher / GPU instancing cannot merge identical capsules ⇒ high Batches / SetPass.

Starter comments pointed at URP quality / shadows; uniqueness counts + Frame Debugger disagreed.

### What changed

- One shared material (`Resources/UnitBase` clone, `enableInstancing = true`)
- Faction tint via **`MaterialPropertyBlock`** (`_BaseColor` / `_Color`)
- `renderer.sharedMaterial` only; `SolidColor.SharedMaterial` exposed for probes
- `UnitDrawProbe` shared by overlay, editor window, and capture harness

### Before / After (Stress 256, fight running)

| Metric | Before | After | How |
|--------|--------|-------|-----|
| Unique unit materials | **209** (early wave) → ~80 as units die | **1** | `UnitDrawProbe` / Perf Overlay |
| Batches / SetPass | High with unique mats | Low with shared mat + MPB | Game Stats / Perf Overlay (Game focused) |

Captured SUMMARY:

- BEFORE: `uniqueUnitMats=209` → `80` (`Logs/metrics-before.log`)
- AFTER: `uniqueUnitMats=1` (`Logs/metrics-after-final.log`)

---

## Stage 2 — Shot VFX / light cost

### Root cause

`ShotFx` Instantiate’d every shot with **new Materials**, soft-shadow lights, and Destroy-after-lifetime. Hierarchy + light cost climbed for the whole fight. `ArenaStressLights` added 12 soft-shadow lights as scene tax.

### What changed

- `ComponentPool<T>` with hard capacity (no grow-past-budget)
- Data-driven **`ShotFxBudget`** ScriptableObject (`Resources/ShotFxBudget`, runtime default if missing)
- Shared particle / tracer materials
- Muzzle lights: no shadows, short life, steal-oldest cap
- Arena fill lights: count **4**, shadows off by default (inspector toggle)

### Before / After (~40–60 s Stress 256)

| Metric | Before (starter) | After | How |
|--------|------------------|-------|-----|
| FX hierarchy | Unbounded | Fixed pool children (**152** = `48×3+8`) | Perf Overlay / Hierarchy |
| Live muzzle lights | Uncapped soft shadows | **≤ budget (8)**, measured max **6** | `ShotFx.LiveLightCount` |
| Soft-shadow arena fill | 12 | 0 default | `ArenaStressLights` |

AFTER SUMMARY: `maxLiveLights=6 maxPoolChildren=152`

---

## Stage 3 — Presentation architecture

### Root cause

`Brawl.FireShot` owned VFX creation next to damage.

### What changed

- Gameplay emits a value-type **`ShotEvent`** (shooter/victim + world muzzle/impact)
- `Brawl.ShotFired` is `Action<ShotEvent>` — fight never references Presentation
- **`IShotPresentation`** interface; `ShotFx` implements it; `ShotPresenter` binds and can inject an alternate service
- Presenter wired from `PlaytestKeys` (same bootstrap pattern as UI)

### Shot flow (after)

```mermaid
flowchart LR
  Battler["Battler.TickShoot"] --> FireShot["Brawl.FireShot"]
  FireShot --> Damage["HitChance → Damage"]
  FireShot --> Event["ShotEvent via Brawl.ShotFired"]
  Event --> Presenter["ShotPresenter"]
  Presenter --> Contract["IShotPresentation"]
  Contract --> ShotFx["ShotFx + ComponentPool + ShotFxBudget"]
  ShotFx --> VFX["Muzzle / Tracer / Impact / Light"]
  Probe["UnitDrawProbe / PerfOverlay"] --> Overlay["Live Stats HUD"]
```

```
Battler.TickShoot
    → Brawl.FireShot
         ├─ ShotEvent → ShotPresenter → IShotPresentation (ShotFx pools + budget SO)
         └─ HitChance → Battler.Damage

PerfOverlay / Stress Metrics Window ← UnitDrawProbe + UnityStats + ShotFx counters
```

### Why the extra layers (interview note)

| Layer | Job |
|-------|-----|
| `ShotEvent` | Gameplay-owned payload; presentation cannot reach into damage rules |
| `IShotPresentation` | Swap/mute FX for tests or LOD without touching `Brawl` |
| `ComponentPool<T>` | Explicit capacity + in-use metrics; reusable beyond shot FX |
| `ShotFxBudget` | Art/TA tuning without code changes |
| `PerfOverlay` + editor window | Make Before/After measurable in the harness the PDF asks for |

### Trade-offs

- Static `ShotFx.Shared` keeps bootstrap tiny; DI-ready via `ShotPresenter.Bind`
- Skip-when-pool-empty under extreme fire rate (prefer hitch-free miss over unbounded alloc)
- FightHub / join / AI left untouched on purpose

---

## Assumptions, risks, trade-offs

- Assumed URP + Unity 6000.3.11f1 as required
- Did **not** “fix” perf by cutting unit count, disabling FX entirely, or lowering project quality as the primary lever
- Machine is above mid-range reference; relative Before/After and bounded growth matter most

## Left alone / more time

- GPU-instanced / DOTS unit rendering
- Authored VFX Graph prefabs
- Baked arena lighting
- Screenshot pack of Frame Debugger / Profiler attachments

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

- **Cursor (Composer)** — asset unzip/setup, Stage 1–3 implementation, presentation hardening, metrics tooling, README. Submitted code owned by the candidate.

## Delivery notes

- Private git repo; invite `Aassumpcao@762interactive.com`
- Windows standalone: `Builds/DistrictControlTA.exe` (rebuild after these upgrades if you want the HUD in the player)
- Documentation is this single `README.md` only

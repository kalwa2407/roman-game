# AAA Roman action: reference breakdown

**Reference only.** This is the genre benchmark (Ryse: Son of Rome, Crytek 2013), used here for art direction and feel.
- We do not copy its characters, armour designs, UI, logos, levels or names.
- We do not use its art or captures inside the game.
- Saved stills sit in `assets/reference/ryse_son_of_rome/images/`. That folder is git-ignored, private and never shipped.

## Videos watched / to watch (links only, not downloaded)
| What | Link |
|---|---|
| Combat overview (official Xbox) | https://www.youtube.com/watch?v=hBsj6n0yj1Q |
| Combat overview trailer | https://www.youtube.com/watch?v=edTyEPNl_Y0 |
| Combat gameplay 1440p | https://www.youtube.com/watch?v=yuBWptGFTc8 |
| Execution chain combo | https://www.youtube.com/watch?v=Q2CSv4DxChM |
| All executions | https://www.youtube.com/watch?v=4R_8qDHl62Y |
| 4K 60 fps PC gameplay | https://www.youtube.com/watch?v=54C0hQjkj_I |
| 4K walkthrough, part 1 | https://www.youtube.com/watch?v=DNde8I0u91E |
| Brutal combat compilation (Series X) | https://www.youtube.com/watch?v=B7o1_-qPSGU |

## Why it reads as AAA, and what that means for Imperial Rome

| Reference trait | Our state now | Action for us (original) |
|---|---|---|
| **Hero detail**: layered segmented armour with gold trim, worn and scratched metal, cloth with weave, blood and dirt | Tripo legatus is decent, but the metal is not reflective | Hero material: real metallic/smoothness mask, detail normal, a dirt/blood overlay layer driven by combat |
| **Close camera**: low over-the-shoulder, shallow DOF in fights, FOV ~45–50 | Over-shoulder camera is done (FOV 50) | Combat camera: tighter (2.0 m), slight DOF on lock-on, short dolly zoom on executions |
| **Grade**: cool desaturated midtones, warm fire highlights, heavy haze, god rays, rain | Warm sunny ACES grade | Add a "battle" volume preset: cooler, lower saturation, stronger fog, volumetric-style light shafts, rain/ash particles |
| **Density**: hundreds of NPCs, smoke, debris, fires, broken props everywhere | 516 crowd + 120 animals; clean city | Battle zone: smoke/ember VFX, burning carts, arrows, debris decals, more dirt and AO on the ground |
| **Materials**: wet stone, mossy rock, dented wood, all with micro-detail | Poly Haven PBR just added | Wetness/puddle variant, moss on low walls, decals (cracks, grime, blood) |
| **Characters**: every soldier is a full high-res model with face detail | Blocky crowd figures | Realistic crowd (generate + rig 6 roles); enemies = barbarian warband models |
| **Combat feedback**: hit-stop, camera shake, blood VFX, slow-mo, sound | None yet | All of these are in the combat prototype below |

## Original melee combat design: "Gladius & Scutum" (prototype scope)
The genre is a melee brawler: shield plus short sword against groups. The rules, names and tuning below are our own.

- **Light attack (LMB / X):** a 4-hit gladius chain. The timing window is about 0.35 s. Pressing in rhythm gives a **Rhythm bonus**: more damage and more Valor.
- **Heavy / shield bash (RMB / Y):** breaks guard and staggers shielded enemies.
- **Block (hold Q / LB):** the scutum blocks frontal hits. If the attacker is in the first 0.2 s of their swing, the block becomes a **Perfect Block**: a counter window and a slow-mo flash.
- **Dodge roll (Space while in combat / B):** gives i-frames for 0.25 s.
- **Takedown (E / A on a staggered or low-HP enemy):** a short cinematic kill.
  - The camera swings, and time drops to 0.4x.
  - Two colour-cued button prompts follow. Success gives Valor and health. A miss still kills, with a lower reward.
- **Valor meter:** filled by hits, perfect blocks and takedowns. When full, press **F** for **Fury**: 8 s of faster attacks with half damage taken. It recolours the grade and adds a red vignette.
- **Enemies:** a barbarian warband.
  - Swordsman: basic.
  - Shield-bearer: needs a bash.
  - Brute: heavy, with an unblockable telegraphed overhead.
  - Archer: ranged.
- Enemy behaviour:
  - At most 2 attack at once; the rest circle around (an attack token system).
  - Each attack has a red flash telegraph.
- **Feel:**
  - 60–90 ms hit-stop on connect, plus camera impulse shake.
  - Blood spark VFX and a hit-react animation.
  - Soft lock-on to the enemy closest to the stick or camera direction.
  - Motion warping: the attacker slides up to 2 m into the target.
- **Animation sources already in the project:**
  - Kevin Iglesias Human Melee FREE (Humanoid): Attack1H L/R, Attack2H, AttackShield, CombatIdle1H, CombatDamage, Death, Polearm. These retarget onto the Legatus avatar.
  - Starter Assets locomotion.
- **Enemy models:**
  - For the prototype, our rigged IR legionary/worker outfits recoloured as barbarians.
  - Later, generated realistic warband models.

## Build order
1. Combat core: player state machine, hit detection (weapon sphere-cast), health, hit-stop, camera shake, lock-on.
2. Enemy AI: attack tokens, telegraphs, block/stagger, death, ragdoll-lite.
3. Takedown, Valor and Fury, plus the HUD (health, valor, prompts).
4. Battle-zone dressing and the "battle" grade preset.
5. Realistic crowd and enemy models, and the hero material upgrade.

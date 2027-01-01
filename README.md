# SEAF Factions

[SEAF Factions](https://github.com/Masterofworlds22/SEAF-Factions) by **Masterofworlds22** brings the Super Earth Armed Forces and the Free Earth Coalition to RimWorld 1.7. The factions are enemies of each other. Both start neutral toward your colony, so you can trade with either side or choose an ally.

**0.3.2** · Package ID `mow.seaffactions` · [Version history](CHANGELOG.md)

With Combat Extended, look for SEAF infantry armor below Free Earth field armor on the Main research tab. Both still require Flak Armor. The Vanilla research layout is unchanged.

## Trade and equipment

Visit a supply depot or trade with a passing arms convoy. Both factions can sell all 46 weapons and grenades in the corresponding SEAF Weapons Lite catalogue, including models you cannot craft. You can buy them before unlocking their research. A typical shipment includes several standard weapons, specialty equipment, grenades and supplies. A depot has a 50% chance to offer one support weapon. For a caravan the chance is 25%.

Each faction has its own uniforms, armor, helmets and packs. Troop roles determine equipment, and faction leaders receive dedicated command gear. With Ideology active, the loyalists follow Managed Democracy and the rebels follow Free Assembly.

## Playing the mod

Use a complete copy of the mod with its artwork. **This repository contains the source and XML only.** The build produces the two runtime assemblies. A working installation also needs the matching visual assets, which are distributed separately from the source.

- Enable Harmony and SEAF Weapons Lite. Load SEAF Factions after Lite.
- Start a new world with both factions enabled. The mod does not add missing factions to existing worlds.
- Combat Extended is optional. Load it before the SEAF mods when enabled. Traders stock compatible ammunition and heat sinks as appropriate under CE settings.
- Ideology and Biotech are optional. Super Destroyer and SEAF Vehicles are independent mods.
- Remove the legacy faction test package, the old Lite emblem add-on and the full weapons prototype from the active mod list. The exact incompatible IDs are in [About.xml](Mod/About/About.xml).

## Building from source

Use Python 3.10 or newer and put `dotnet` on PATH. The reference build used Python 3.12, .NET SDK 6.0.202, RimWorld 1.7.5041 rev1065, SEAF Weapons Lite 0.14.0 RC2 and Combat Extended 17.8. The script invokes Roslyn directly with local references. It downloads nothing and does not install or launch the game.

Set the following environment variables in your shell. Paths may contain spaces.

| Variable | Local path | Needed to compile |
| --- | --- | --- |
| `RIMWORLD17` | RimWorld 1.7 directory containing `Assembly-CSharp.dll`, `UnityStubs.dll` and the game runtime libraries | Both |
| `HARMONY17` | Full path to the 1.7 build of `0Harmony.dll` | Both |
| `LITE17` | SEAF Weapons Lite root containing `Common/Assemblies/SEAFHD2.Core.dll` and `CE/Assemblies/SEAFHD2.CE.dll` | CE |
| `CE17` | Combat Extended root containing `Assemblies/CombatExtended.dll` | CE |

Run one of these commands from the checkout. The first builds both variants. Lite is required in game even when building only the vanilla assembly.

```sh
python build.py
python build.py --backend vanilla
python build.py --backend ce
```

Output goes to `Build/Vanilla/Assemblies/SEAF.Faction.dll` and `Build/CE/Assemblies/SEAF.Faction.dll`. [LoadFolders.xml](Mod/LoadFolders.xml) loads `Common` plus exactly one of these backends. Keep the two assemblies in separate folders.

For an exact reproduction, install the recorded SDK and use `--verify`. Ordinary builds prefer that SDK, falling back to an installed stable SDK 6 or newer. Different toolchains or reference versions can change the result. To compare with an unpacked mod, point `--compare` at the folder containing `About` and `LoadFolders.xml`.

```sh
python build.py --verify
python build.py --verify --compare "/path/to/SEAFFactions"
```

`--verify` checks the SDK version, the recorded reference hashes for the selected backend and the resulting SHA-256 hashes in [build-info.json](build-info.json). `--compare` checks the XML inventory, XML bytes and selected DLL bytes against the supplied package. Together they also verify the complete unpacked distribution, including artwork and notices. Use a clean extraction for that comparison. Extra files, including local Workshop metadata, change the result. These checks do not run the game.

## Source layout

- [Source/Shared](Source/Shared) contains faction relations, ideology, trade, duties, outfitting and equipment handling.
- [Source/CE](Source/CE) adds ammunition supply and CE equipment handling.
- [Mod](Mod) contains the shipped metadata, definitions, conditional load folders and patches.
- [build.py](build.py) preserves the release compiler input order. The checked-in bootstrap carries the assembly version materialized by the original release process. Its legacy Harmony patch owner is independent of the package ID.

Include the current root `LICENSE` and `THIRD_PARTY_NOTICES.md` in the mod folder when packaging this build.

## License and credits

[SEAF Factions](https://github.com/Masterofworlds22/SEAF-Factions) by **Masterofworlds22** uses [CC BY-NC-ND 4.0 with additional permissions](LICENSE) for the original material covered by the license. You can share it unchanged for noncommercial purposes with credit and the required notices.

You can publish free translations, compatibility patches and original add-ons that require this mod. Freely accessible monetized gameplay videos, livestreams and voluntary tips are welcome. Paid copies, paywalls and paid early access are outside these permissions. See [third-party notices](THIRD_PARTY_NOTICES.md) for separate rights and credits.

> Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.

# Ranged Weapon Expansion

A Meitou Client code mod for Kenshi. Version **0.0.3** was tested in game with **Meitou Client v0.62.0 (API 11)** on Windows x64.

This port of **Ranged Weapon Expansion** from [KenshiExtensionPlugin](https://github.com/Lucius64/KenshiExtensionPlugin) by Lucius64 applies existing FCS settings to crossbows and turrets. Meitou Client v0.57.0 could already load the records and show the required skill in the crossbow tooltip, but the requirement did not affect shot deviation. Weapon bleed and target damage modifiers were also missing from hit calculations.

## Features

| FCS field | Effect |
|---|---|
| `accuracy perfect skill` | The average of Perception and Crossbows or Turrets reduces random shot deviation. Reaching the requirement removes this deviation. A requirement below 1 also removes it. |
| `bleed mult` | Replaces the default weapon bleed multiplier of 2 when present. The ammunition multiplier still applies. |
| `robot damage mult`, `animal damage mult`, `human damage mult` | Applies one multiplier to piercing damage before armour, checking robots first, then animals, then humans. The default is 1. |
| `race damage` | Further multiplies damage by the first matching race entry’s Value0 divided by 100. A value of 150 means 1.5×. |

For example, with 10° base deviation and a skill average of 25, a requirement of 100 leaves 7.5° of deviation. A requirement of 25 leaves 0°. The crossbow HUD and turret building panel use the same calculation as the shot. An unmanned turret shows its base deviation. Characters can fire below the requirement, and a shot with zero deviation can still miss a moving target.

## Installation

Copy the entire built `artifacts/RangedWeaponExpansion_Meitou` folder into the Kenshi mods directory used by Meitou Client. Enable it in the launcher and check the startup log for `Ranged Weapon Expansion v0.0.3 initialized: 7 hooks`. The `mod/` directory contains build inputs only. All features are active when the mod is enabled. Neither RE_Kenshi nor KEP is required.

## Build and test

Use the .NET 11 SDK (tested with 11.0.101), the extracted [Windows x64 release](https://github.com/VlcekM/MeitouClient/releases/tag/v0.62.0) and the matching Meitou source. Run from the repository root in PowerShell. Adjust the DLL folder to your installation.

```powershell
git clone --depth 1 --branch v0.62.0 https://github.com/VlcekM/MeitouClient.git ..\MeitouClient-0.62.0
$client = '..\Meitou-0.62.0-win-x64'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-Test.ps1 -MeitouDir $client -MeitouSource ..\MeitouClient-0.62.0
```

The headless checks exercise mod loading, combat, HUD and turret panel values, and patch removal. Expect 31 PASS lines ending with `PASS restored HUD`. Rendering requires a separate in-game check.

## Compatibility

Version 0.0.3 removes the manifest restriction that limited loading to v0.57.0. The same DLL passed automated tests on v0.57.0, v0.61.0 and v0.62.0. Other versions may still be incompatible. Shot and damage calculations are unchanged.

Players and NPCs use the final FCS records in load order. Existing mods can supply these values without editing their records. No FCS definitions or save records are added. Armour penetration, reload speed and experience are unchanged. Plugins that generate their own projectiles may bypass these calculations.

Tested alone and in both load orders with [Dodge Expansion v0.0.2](https://github.com/lolulile/Dodge-Expansion-Meitou-Client-Plugin-). To repeat the optional tests, set `RWE_TEST_DE` to the absolute path of the built DodgeExpansion_Meitou folder and run the build script twice, once with `DE_FIRST=0` and once with `DE_FIRST=1`.

## 日本語

Lucius64氏のKenshiExtensionPluginにある「Ranged Weapon Expansion」をMeitou Client向けに移植しました。v0.57.0で読み込めていても射撃や命中時の計算に反映されていなかった要求スキル、出血倍率、対象別・種族別のダメージ倍率を有効にします。クロスボウのHUDと砲台の建物パネルにも射撃時と同じ計算による偏差を表示します。

v0.0.3でMeitou Client v0.57.0のみに読み込みを制限していた指定を削除し、v0.62.0でゲーム内の動作を確認しました。射撃精度やダメージの計算式に変更はありません。

プレイヤーとNPCの両方に適用されます。既に対象項目を設定しているMODはそのまま使えます。ビルド後はartifacts内のRangedWeaponExpansion_Meitouフォルダーをmodsにコピーし、ランチャーで有効化してください。

## License

[GNU GPL version 3](LICENSE). See [NOTICE.md](NOTICE.md) for attribution and the original implementation.

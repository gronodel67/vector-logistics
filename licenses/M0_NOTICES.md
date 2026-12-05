# M0 internal build notices

## Original project work

M0 geometry, palette, UI icons and six short synthesized cues are authored in the checked-in project generator sources. No paid service or third-party model/image was used for these assets. Asset hashes are in M0_ASSETS.json. The owner approved visual direction A on 2026-11-02. Final in-game art review is recorded separately in the visual-pass evidence.

## Inter 4.1

Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter). Inter Regular was acquired from the official Inter 4.1 release on 2026-11-01. License: SIL OFL 1.1; complete license in Inter-OFL.txt. The static SDF atlas is derived from that font and validated for both Russian and English M0 catalogues.

## TextMeshPro and Unity packages

TextMeshPro essential-resource shader inputs originate from Unity Technologies. The copied shader/include came from the original installed uGUI 2.6 package; the selected runtime uses TextMeshPro 3.0.9 and uGUI 1.0.0 with Unity 2022.3.62f3. Unity Companion License: https://unity.com/legal/licenses/unity-companion-license. The local package license snapshots are retained below licenses. Package identities and resolved versions are in Packages/packages-lock.json and BuildManifest.json.

## Owner-selected music in historical builds

The music set installed on 2026-11-28 has separate [credits and source notices](GAMEPLAY_MUSIC_NOTICES.md).

Assets/music/mus_work_01.ogg is the original owner-provided Suno Pro export, generated and exported on 2026-10-21 (owner confirmation on 2026-11-02). SHA-256: 5a2af60a65c16b44f554098e3034113fe7bdf1a4458364b4325af717d49a93b1. It is unpublished and has no public track URL. Source identification and authorization are recorded in M0_OWNER_FACTS.json; provider/prompt history remains in audio-jobs.json. The [official paid-plan rights page](https://help.suno.com/en/articles/9601665), checked 2026-11-02, explicitly includes video-game use. This is a current policy check supported by the owner's plan/date declaration; an October account receipt and historical terms snapshot were not supplied. Terms: https://suno.com/terms.

## Visual pass A original assets

Author: Vector Logistics project, procedural authoring in M0ArtBuilder.cs, IconLibrary.cs, UiTheme.cs and VisualTerrain.shader; creation date 2026-11-02. Source: this repository, assets identified by M0_ASSETS.json. No external model, icon set, texture or rasterized concept image was imported. The 54 icons, 64x32 palette atlas, 24 model prefabs and vertex-colour terrain shader are original project assets. ImageGen concept sheets remain reference material under docs/art/concepts and are not shipped in the player. Inter and Unity package notices above cover the actual external runtime inputs.

Экран результата от 06.11.2026 использует геометрию проекта из `OutcomeEmblem.cs`, прежние Inter и пиктограммы. В исходном шейдере TextMeshPro Mobile сохранён вариант мягкого подслоя для свечения заголовка; лицензия Unity Companion License прежняя. [Концепт ImageGen](../art/concepts/11-outcome.source.json) хранится отдельно от игровых ресурсов.

## Detail pass original assets, 2026-11-03

44 model prefabs replace the earlier 24-model set. The editable source is `art-source/detail-pass/vector-logistics-detail.blend`, authored through Blender MCP 5.2.3 LTS using `generate.py`; mesh interchange and three LODs are retained in `Assets/VectorLogistics/Art/DetailModels`. Grass, dry grass, clover, ferns, flowers, reeds, shrubs, six tree species, two universal worker appearances and per-building construction states are original project work. Ground grain and foliage/water shaders are also authored in the repository. No external models or textures were acquired. See `detail-pass-originals.md` and `M0_ASSETS.json` for provenance. Concepts are references and are not shipped as textures.

## Tooling

The NSISBI extraction helper is an adaptation of MIT-licensed tooling; its attribution/license is in tooling-nsisbi-MIT.txt. It is not linked into either player. No Unity installer, SDK or toolchain binary is included in the game archives.

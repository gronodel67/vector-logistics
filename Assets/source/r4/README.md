# Ассеты R4

`expedition-cover.png` — декоративная иллюстрация экрана создания, создана встроенным Image Gen 27.10.2026. Производный WebP 960×640 находится в `apps/client/public/assets/post-mvp/r4/v1/expedition-cover.webp`. Иллюстрация не кодирует состояние экономики.

Промпт: “Use case: stylized-concept. Asset type: landscape cover illustration for the Russian browser logistics simulation Vector, expedition selection screen. Primary request: an industrial island archipelago working together on a deepwater port construction project. Style: polished restrained isometric 3D game illustration, matte physical materials, realistic industrial proportions, not cartoon toys. Composition: wide 3:2 landscape, one large port island in foreground with construction crane, unfinished dock frame and steel stock, small cargo ship crossing calm water toward two forest and mining islands behind. Color palette: slate blue sea, warm concrete, muted green vegetation, small amber safety markings. Soft overcast daylight. No people, no text, no letters, no numbers, no UI, no logos, no watermark. Readable silhouette at small card size. The image is decorative; it must not imply any gameplay state.”

Кодовые модели трёх проектов: `apps/client/src/game/visual/R4ProjectLayer.tsx`, layoutVersion=1. Используются стандартные Three BoxGeometry/RingGeometry, объединённые в один vertex-colored пакет на проект, и MeshStandardMaterial; загрузка GLB/текстур не требуется. Стадии определяются только подтверждённым projectStage. Никаких производственных эффектов сама модель не создаёт. Реестр с SHA256: `apps/client/public/assets/post-mvp/r4/v1/manifests/projects.json`.

Звуки переиспользуют принятые AudioManager cues `ui_warning`/`ui_confirm`; новая музыка и звуковые файлы не генерировались.

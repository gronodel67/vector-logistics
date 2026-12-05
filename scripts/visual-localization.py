"""Authored RU/EN presentation copy. Does not alter game configuration or rules."""
import json,re
from pathlib import Path
root=Path(__file__).resolve().parents[1]/'Assets/VectorLogistics/Content/Localization'
ru=json.loads((root/'ru.json').read_text(encoding='utf-8-sig'))
short={
'brand.title':'Вектор Логистики','brand.eyebrow':'ИНДУСТРИЯ В ДВИЖЕНИИ','brand.tagline':'Постройте путь от руды до стали.',
'menu.credits':'Авторы','new.contract':'Контракт: сталь','new.seed':'Зерно мира','new.invalidSeed':'Введите целое число 0–4294967295.','command.queued':'Команда принята. На паузе ожидает продолжения.',
'build.plan':'Готовый план','build.cancelSite':'Отменить стройку','build.removeRoad':'Удалить дорогу','action.center':'На карте','inspector.gate':'К въезду',
'building.Camp':'Бытовки','building.Mine':'Рудник','building.Steelworks':'Сталелитейный завод','building.Gate':'Въезд','building.RecoveryCache':'Возвратный груз',
'resource.Boards':'Доски','resource.Steel':'Сталь','resource.IronOre':'Руда','resource.Coal':'Уголь',
'route.template':'Стальная цепь','route.assign':'Грузовик {0}','route.facility':'{0}','route.disable':'Приостановить','route.any':'Любой груз','route.own':'Свой груз','route.full':'Ждать груз','route.immediate':'Без ожидания','route.valid':'Маршрут проверен.','route.mapPreview':'На карте','route.mapHint':'Черновик на карте. Откройте «Маршрут», чтобы продолжить редактирование.',
'market.bundle':'Стартовый комплект','market.buyTruck':'Заказать грузовик','market.orders':'Заказы','market.order':'Заказать','hire.recruit':'Нанять','save.backup':'Резервная копия','save.confirmOverwrite':'Повторите «Сохранить», чтобы заменить запись с резервной копией.',
'save.done':'Игра сохранена.','save.loaded':'Игра загружена.','save.busy':'Запись данных…',
'outcome.Won':'Контракт выполнен','outcome.LostDeadline':'Срок истёк','outcome.LostInsolvency':'Компания неплатёжеспособна',
'inspector.entity':'{0}\nПозиция: {2}, {3}','inspector.job':'Производство: {1} работы','inspector.incoming':'Доставка: {1}','inspector.road':'Дорога: ({1},{2}) → ({3},{4})',
'worker.info':'Настроение: {0}/100\nЗадача: {1}\nДолг зарплаты: {3} кр.','inspector.labor':'Рабочие: {1} / {0}','inspector.stage':'{0} · работа {1}',
'orders.row':'{1} · {2}\nПрибытие: {3}\n{4}',
'credits.text':'Вектор Логистики\n\nМодели, атлас, пиктограммы и интерфейс — собственная работа проекта.\nInter 4.1 — The Inter Project Authors, SIL OFL 1.1.\nUnity / TextMeshPro — Unity Technologies, Unity Companion License.\nШесть оригинальных звуков одобрены владельцем. Музыка: предоставленный владельцем экспорт Suno Pro; дата экспорта и исторические условия ещё не зафиксированы.\n\nПолные источники и лицензии: M0_NOTICES.md, M0_ASSETS.json, licenses.\nКонцепты ImageGen использованы только как ориентир; не входят в игровые текстуры.',
'display.capHint':'Лимит действует без VSync. F3 — диагностика.',
'controls.short':'WASD · Q/E · колесо · Space — пауза',
}
ru.update(short)
ru.update({
'reason.None':'Работает',
'reason.InsufficientCash':'Не хватает денег. Проверьте финансы.',
'reason.InsufficientMaterials':'Нет материалов для текущей стадии.',
'reason.NoArrivedWorkers':'Нет свободных прибывших рабочих.',
'reason.NoHousing':'Нет свободных готовых кроватей.',
'reason.WorkerLimit':'Достигнут лимит: 20 рабочих.',
'reason.VehicleLimit':'Достигнут лимит: пять грузовиков.',
'reason.RouteLimit':'Доступен один маршрут. Измените существующий.',
'reason.InvalidPlacement':'Нужны свободная ровная земля и соседний подъезд.',
'reason.SlopeExceeded':'Перепад высоты превышает один метр.',
'reason.NoPath':'Нет пути. Соедините подъезды готовой дорогой.',
'reason.DestinationFull':'Получатель заполнен. Освободите место.',
'reason.WaitingCargo':'Ожидается груз. Проверьте запас источника.',
'reason.GenerationInvariantFailed':'Ошибка генерации. Сохраните зерно мира.',
'reason.GraphicsUnavailable':'Графика недоступна. Windows: DX11. Linux: OpenGL Core.',
'reason.SaveVersionUnsupported':'Старый рельеф: начните новый контракт.',
'reason.RoadClosing':'Дорога закрывается. Машины завершают проезд.',
'settings.longStrings':'Длинные строки',
})
ru['market.quote']=ru['market.quote'].replace('Доступно C:', 'Доступно:')
new={
'ui.details':('Подробнее','Details'),'ui.empty':('Пока пусто','Nothing here yet'),'ui.noOrders':('Заказов пока нет','No orders yet'),'ui.noSaves':('Нет сохранений','No saved games'),'ui.noStops':('Добавьте остановки','Add route stops'),
'ui.cash':('Деньги','Cash'),'ui.profit':('Прибыль','Profit'),'ui.steel':('Сталь','Steel'),'ui.deadline':('Осталось дней','Days remaining'),'ui.goal':('{0} / {1}','{0} / {1}'),'ui.day':('День {0}','Day {0}'),
'ui.about':('О программе','About'),'ui.language':('Язык','Language'),'ui.ru':('Русский','Russian'),'ui.en':('English','English'),
'ui.screen':('Экран','Display'),'ui.audio':('Звук','Audio'),'ui.access':('Доступность','Accessibility'),'ui.animations':('Анимации интерфейса','UI animations'),'ui.motionFull':('Полные','Full'),'ui.motionReduced':('Уменьшенные','Reduced'),'ui.motionOff':('Выключены','Off'),'ui.systemMotion':('Система уменьшает движение','System requests reduced motion'),
'ui.help':('Управление','Controls'),'ui.stopEdit':('Править остановку','Edit stop'),'ui.routeCheck':('Проверить маршрут','Validate route'),'ui.truckAssign':('Назначить','Assign'),'ui.price':('{0} кр.','{0} cr.'),'ui.wait':('Ожидание','Wait'),
'ui.minutes':('{0:0.0} мин.','{0:0.0} min'),'ui.work':('Работа: {0}','Work: {0}'),'ui.workers':('Рабочие','Workers'),'ui.materials':('Материалы','Materials'),'ui.progress':('Строительство','Construction'),'ui.stock':('Запасы','Stock'),'ui.status':('Состояние','Status'),
'ui.pauseTitle':('Пауза','Paused'),'ui.pauseTip':('Пауза · Space','Pause · Space'),'ui.buildTip':('Строительство · B','Construction · B'),'ui.resume':('Вернуться','Resume'),'ui.saveTip':('Быстрое сохранение · F5','Quick save · F5'),'ui.version':('Версия {0}','Version {0}'),
'ui.aboutBody':('Сборка: {0}\nПроверенное окружение: {1}\nF3 — частота кадров, p99 и VSync.\nМинимальное железо и другие мониторы требуют отдельной проверки.','Build: {0}\nObserved environment: {1}\nF3 shows frame rate, p99 and VSync.\nMinimum hardware and other displays need separate checks.'),
'ui.oldSave':('Старое сохранение несовместимо с новым рельефом. Начните новый контракт.','This save uses the old terrain. Start a new contract.'),
'ui.step':('{0}','{0}'),'ui.delivery':('Доставка','Delivery'),'ui.expenses':('Обязательства','Liabilities'),'ui.ownSteel':('Собственная сталь','Own steel'),'ui.routeHelp':('Остановки и операции','Stops and operations'),
}
ru.update({k:v[0] for k,v in new.items()})
english=r'''brand.title|Vector Logistics
brand.eyebrow|INDUSTRY IN MOTION
brand.tagline|Build the journey from ore to steel.
build.status|{0}\nObserved: {1}\nMinimum hardware and older systems remain unverified.
menu.continue|Continue
menu.new|New contract
menu.load|Load
menu.credits|Credits
menu.exit|Exit
nav.build|Construction
nav.route|Route
nav.market|Supplies
nav.hire|Recruitment
nav.contract|Contract
nav.ledger|Finances
nav.save|Save game
nav.settings|Settings
nav.menu|Menu
new.contract|Steel contract
new.preview|Advance: {0} cr.\nExpedition: −{1} cr.\nGoal: profit ≥ {2} cr. and {3} units of own steel.\nDeadline: {4} days. Seven consecutive days in debt causes failure.
new.seed|World seed
new.seedPlaceholder|0–4294967295
new.random|Random seed
new.invalidSeed|Enter an integer from 0 to 4294967295.
new.starter|Paid expedition: 8 workers, a truck, a construction machine, 8 beds, 20 boards and 8 construction steel. Arrival takes 129 ticks.
new.start|Start expedition
hud.finance|Cash {0} cr. · Profit {1} / {2} cr. · Steel {3} / {4}
hud.time|Day {0} · {1:0.0} days remaining · {2}
speed.pause|Pause
speed.x|×{0}
clock.behind|Simulation catching up
command.queued|Command accepted. Waiting while paused.
controls.short|WASD · Q/E · wheel · Space to pause
controls.full|WASD / arrows: move. Q/E / middle mouse: rotate. Wheel: zoom. Space: pause. 1/2/4: speed. B: construction. R: rotate building. Left click: select/place. Right click: cancel. F5: quick save. Esc: back. Tab / Shift+Tab, arrows, Enter: navigate.
action.close|Close
action.center|Show location
action.up|Move up
action.down|Move down
action.delete|Remove
build.instructions|Select an object, then a map location. R rotates. Roads need a start and end. Teal outline: valid. Red outline: revise placement.
build.cost|{0} cr. · boards {1} · steel {2} · work {3}
build.hint|Choose a location. R to rotate; right click to cancel.
build.roadEnd|Choose the road end. The path runs horizontally, then vertically.
build.cancelTool|Cancel placement
build.cancelSite|Cancel construction
build.removeRoad|Remove road
build.planDescription|First-contract plan: warehouse (10,17), dormitory (10,21), mine (24,17), steelworks (18,17), and 24 road sections at y=16. Uses ordinary paid commands.
build.plan|Starter plan
building.Camp|Site cabins
building.Warehouse|Warehouse
building.Bunkhouse|Dormitory
building.Mine|Iron mine
building.Steelworks|Steelworks
building.Road|Road
building.Gate|Entrance
building.RecoveryCache|Recovered cargo
stage.Site|Foundation
stage.Frame|Frame
stage.Ready|Ready
stage.Cancelled|Cancelled
resource.Boards|Boards
resource.Steel|Steel
resource.IronOre|Iron ore
resource.Coal|Coal
origin.StarterImported|Expedition import
origin.MarketImported|Market import
origin.OwnExtracted|Own extraction
origin.OwnProduced|Own production
vehicle.Truck|Truck
vehicle.Machine|Excavator
vehicle.Bus|Recruitment bus
worker.universal|Worker
worker.info|Mood: {0}/100\nTask: {1}\nUnpaid wages: {3} cr.
inspector.title|Inspector
inspector.entity|{0}\nPosition: {2}, {3}
inspector.stage|{0} · work {1}
inspector.labor|Workers: {1} / {0}
inspector.job|Production: {1} work
inspector.vehicle|Stop {0} · operation {1}\nTransferred {2}/{3} · wait {4} ticks
inspector.stock|Stock {0}/{1}
inspector.lot|{0}: {1} · {2}
inspector.reserved|Reserved incoming space: {0}
inspector.incoming|Delivery: {1}
inspector.road|Road: ({1},{2}) → ({3},{4})
inspector.gate|Show entrance
market.description|Pay for goods and transport. Cargo arrives at the entrance after 150 ticks and is then transported physically.
market.quantity|Quantity
market.quote|Unit price {0} cr. × {1}\nGoods: {2} cr.\nTransport: {3} cr.\nTotal: {4} cr. · arrival in {5} ticks\nAvailable cash: {6} cr.
market.order|Order
market.bundleDescription|First order: 40 boards, 24 construction steel, 40 coal. Goods cost 1080 cr.; transport costs 124 cr.
market.bundle|Starter supplies
market.truckPrice|Truck: {0} cr. + {1} cr. transport. Arrival in {2} ticks. Maximum five trucks including orders.
market.buyTruck|Order truck
market.noCancel|Paid orders cannot be cancelled. Imported steel is for construction; it cannot be sold or count toward the contract.
market.orders|Orders
hire.description|Workers arrive by bus and walk home. A completed road to housing is required. Wages: 2 cr. per worker per day.
hire.capacity|Workers including orders: {0}/{1}\nFree completed beds: {2}
hire.quote|Quantity {0}\nAgency: {1} cr.\nTransport: {2} cr.\nTotal: {3} cr.\nPreparation: {4} ticks, then bus travel.
hire.recruit|Recruit
hire.mood|Mood reflects paid wages. In M0 it does not change productivity or trigger departures.
orders.row|{1} · {2}\nArrival: {3}\n{4}
route.description|One cyclic route serves up to five trucks. Repeated stops are allowed. Quantity is per visit. Cargo stays on board when roads break or destinations fill.
route.name|Route name
route.template|Steel chain
route.buildFirst|Complete the warehouse, mine and steelworks, then connect them to the entrance.
route.addStop|Add stop
route.stop|Stop {0}
route.facility|{0}
route.load|Load
route.unload|Unload
route.any|Any origin
route.own|Own cargo
route.full|Wait for cargo
route.immediate|No waiting
route.timeout|Timeout in ticks
route.timeoutHint|Wait 1–600 ticks. Quantity 10 fills all free truck space.
route.addLoad|Add loading
route.addUnload|Add unloading
route.validate|Validate route
route.apply|Apply
route.enable|Start
route.disable|Suspend
route.valid|Route checked.
route.cargoWarning|Cargo is preserved. Edits take effect after the current unit or at the next safe node.
route.assign|Truck {0}
route.steel|Steel chain
ledger.summary|Advance: {0} cr.\nCash: {1} cr.\nProfit: {2} cr.\nUnpaid wages: {3} cr.\nUnpaid upkeep: {4} cr.
ledger.row|Tick {0} · {1} · {2} cr. → {3}
contract.conditions|Cash: {0} cr. · advance: {1} cr.\nProfit: {2} / {3} cr.\nOwn steel: {4} / {5}\nDeadline: tick {6} · now {7}\nConsecutive negative ticks: {8} / {9}
contract.recipe|Mine: 2 own ore per 40 worker ticks.\nSteelworks: 2 own ore + 1 imported coal → 1 own steel per 80 worker ticks.\nEntrance sale price: 300 cr. per unit.\nProfit and delivery goals must both be reached. Insolvency resets at zero cash.
contract.version|Seed {0} · {1}\nConfig {2}\nBuild {3}\nFinal tick {4} · x1 time {5}\nActive real time {6}s · paused {7}s
outcome.title|Contract result
outcome.Running|Contract in progress
outcome.Won|Contract complete
outcome.LostDeadline|Deadline missed
outcome.LostInsolvency|Company insolvent
save.description|Slot: 1–32 Latin letters, digits, _ or -. F5 saves to quick. Loading replaces the session only after validation.
save.slot|Slot name
save.save|Save
save.load|Load
save.backup|Backup copy
save.busy|Writing data…
save.done|Game saved.
save.loaded|Game loaded.
save.confirmOverwrite|Press Save again to replace the slot and keep a backup.
save.atomic|Checksummed temporary write and atomic replacement. Damaged files never replace the running session. Backups load only through the explicit backup command.
settings.resolution|Resolution
settings.720|1280 × 720
settings.1080|1920 × 1080
settings.window|Windowed
settings.fullscreen|Borderless fullscreen
settings.graphics|Graphics
settings.low|Low · no shadows
settings.medium|Medium · shadows
settings.scale|Interface scale
settings.motion|Smooth camera
settings.reducedMotion|Reduced motion
settings.music|Music
settings.sfx|Sound effects
settings.longStrings|Long-string diagnostic
audio.reviewStatus|Six cues approved by the owner. Music supplied by the owner. Channel volume: 0–100.
audio.reviewCue|Preview: {0}
audio.cue.0|Selection
audio.cue.1|Confirmation
audio.cue.2|Warning
audio.cue.3|Construction complete
audio.cue.4|Production started
audio.cue.5|Shipment / sale
audio.cue.6|Music loop
credits.text|Vector Logistics\n\nModels, atlas, icons and interface are original project work.\nInter 4.1: The Inter Project Authors, SIL OFL 1.1.\nUnity / TextMeshPro: Unity Technologies, Unity Companion License.\nSix original cues approved by the owner. Music: owner-provided Suno Pro export; generation/export on 21 October 2026 confirmed by the owner.\n\nFull sources and licenses: M0_NOTICES.md, M0_ASSETS.json, licenses.\nImageGen concepts are references only and are not included as game textures.
inspector.deposit|Known iron deposit\nPosition: {0}, {1}\nRemaining: {2} units\nPlace the mine over this marker.
trace.off|Diagnostic log off
trace.on|Local command log
trace.failed|Could not write diagnostic log. Recording stopped; play continues.
save.metadata|{0} · tick {1}\n{2} · {3}\n{4}
save.invalidMetadata|{0} · {1}\n{2}
save.backupValid|Backup validated
save.backupAbsent|No validated backup
command.deficit|Required {0}, available {1}, shortfall {2} credits.
trace.limit|Command log reached 64 MiB. Recording stopped; the complete file was retained.
build.preview|{0}: {1}\nPrice {2} cr. · boards {3} · steel {4}\nArrived workers: {5}. Materials travel physically.
kit.normal|Normal
kit.hover|Hover
kit.pressed|Pressed
kit.disabled|Disabled
kit.focus|Focus
inspector.expedition|Paid starter expedition\nTravelled {0}m of 32m.\nEight workers, a truck and an excavator arrive at tick {1}.
worker.wage|Wages: {0} cr./day · joined at tick {1} · bed {2}
route.mapPreview|Show map
route.mapHint|Draft on map. Open Route to continue editing.
display.1440|2560 × 1440
display.vsync|Vertical sync (VSync)
display.on|On
display.off|Off
display.frameLimit|Frame limit
display.unlimited|Unlimited
display.fps|{0} FPS
display.capHint|Limit applies without VSync. F3 shows diagnostics.
display.overlay|FPS: {0:F1} · frame: {1:F2} ms\np99: {2:F2} ms · up to 600 frames\nVSync: {3} ({4}) · {5:F2} Hz\n{6} × {7} · {8}'''
en={k:v.replace('\\n','\n') for k,v in (line.split('|',1) for line in english.splitlines())}
en.update({k:v[1] for k,v in new.items()})
en['settings.longStrings']='Long strings'
reasons=['Working','Not enough cash','Not enough materials','No workers have arrived','No housing available','Worker limit reached','Truck limit reached','Route limit reached','Cannot build here','Slope is too steep','No available path','Destination is full','Waiting for cargo','Waiting for a clear lane','Deposit exhausted','Wrong cargo origin','Imported cargo cannot be resold','Route has changed; reopen it','Conflicting command','Session command limit reached','Map generation failed','Disk is full','Save permission denied','Could not write save','Save checksum mismatch','Save uses an older map; start a new contract','Save exceeds size limits','Save validation failed','Configuration mismatch','Graphics unavailable','Invalid command','Contract has ended','Waiting for expedition','Command queued','Handling cargo','Road closing','Invalid input']
reason_keys=list(k for k in ru if k.startswith('reason.'))
for k in reason_keys:
    enum=k.split('.')[1]
    source=(root.parent.parent/'Core/Model/GameState.cs').read_text(encoding='utf-8-sig')
    index=int(re.search(r'\b'+enum+r'=(\d+)',source).group(1));en[k]=reasons[index]
families={'ledgerKind.':['Advance','Expedition','Construction','Operation','Own steel sale','Wages','Upkeep','Goods / agency','Transport']}
for prefix,values in families.items():
    for i,value in enumerate(values):en[prefix+str(i)]=value
for k in ru:
    if k not in en and k.startswith(('vehicleStatus.','task.','orderKind.','orderStatus.')):
        en[k]=re.sub(r'(?<=[a-z])(?=[A-Z])',' ',k.split('.')[1]).capitalize()
missing=set(ru)-set(en)
if missing:raise SystemExit('Missing translations: '+str(sorted(missing)))
for k in ru:
    if set(re.findall(r'\{(\d+)',ru[k]))!=set(re.findall(r'\{(\d+)',en[k])):raise SystemExit('Placeholder mismatch '+k)
    for locale, catalog in [('ru',ru),('en',en)]:
        if re.search(r'\?{3,}',catalog[k]):raise SystemExit('Damaged text '+locale+': '+k)
        if k.startswith('reason.') and len(catalog[k].split())>10:raise SystemExit('Long error '+locale+': '+k)
for name,data in [('ru',ru),('en',en)]: (root/(name+'.json')).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('Written',len(ru),'matching RU/EN keys')

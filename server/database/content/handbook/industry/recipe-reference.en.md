# Recipes and capacity
<!-- synonyms: recipe table, input, output, capacity, jobs -->
Every Normal m4.1 recipe with quantities, work and job slots.

## Extraction {#extractors}

| Site | Source | Output per cycle | Work | Jobs |
| --- | --- | --- | --- | --- |
| Iron mine | Iron deposit | 2 iron ore | 40 | 2 |
| Coal mine | Coal deposit | 2 coal | 50 | 2 |
| Logging camp | Timber deposit | 2 logs | 40 | 2 |
| Oil field | Oil deposit | 2 crude oil | 50 | 2 |

Extractors draw from deposits and have 40 units of output capacity. When a processor is empty, check whether a batch is available upstream and can be loaded.

## Processing and final assembly {#processing}

| Site | Input per cycle | Output per cycle | Work | Jobs |
| --- | --- | --- | --- | --- |
| Steelworks | 2 ore + 1 coal | 1 steel | 160 | 2 |
| Sawmill | 2 logs | 2 boards | 140 | 2 |
| Refinery | 2 crude oil | 1 petroleum products | 160 | 2 |
| Parts plant | 2 steel | 1 machine parts | 1,200 | 2 |
| Furniture factory | 4 boards | 1 furniture | 1,100 | 2 |
| Chemical plant | 2 petroleum products | 1 industrial chemicals | 1,250 | 2 |

For these facilities, the Normal preset specifies 40 units of input capacity and 20 units of output capacity. Work is the amount of labour. Calendar time also includes shifts, shipping and clearing the output. Earlier rules can have different recipes and facilities.

[Production chains](help:production-chains) · [Cargo reference](help:resources-and-goods) · [Orders and sales](help:market-and-shipping)

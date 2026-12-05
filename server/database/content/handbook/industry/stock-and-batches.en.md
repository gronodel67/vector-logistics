# Storage, batches and reservations
<!-- synonyms: inventory, buffer, empty warehouse, batch origin, reserved stock -->
Tell capacity from available goods and trace cargo from production to contract credit.

## Four numbers {#warehouse}

Check the physical balance, reserved quantity, free space and cargo in transit. A reservation belongs to the same batch, so count it only once. A load can wait for the requested resource, and an unload can wait for room at the destination. Read the operation's status before editing the route.

## Origin {#origin}

Starter imports, market imports, local extraction and local production have distinct histories. Transport, splitting a batch and transferring through a station preserve its origin. A finished product must meet the contract's origin requirements. A steel label by itself tells you little about whether a particular lot qualifies.

## Organise buffers {#buffers}

1. Separate raw materials, building supplies and shipments bound for the gate. Watch total capacity.
2. If a station is full, arrange or allow suitable outbound freight. Hold off on another inbound batch until there is room.
3. Find the exact operation that stopped: reservation, loading, transit or transfer.

[Cargo reference](help:resources-and-goods) · [Stations](help:station-yard) · [Credit and market](help:market-and-shipping#settlement)

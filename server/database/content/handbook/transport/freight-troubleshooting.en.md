# Why vehicles stop
<!-- synonyms: truck won't move, train waiting, no path, stalled route -->
Checks for each status and an order for restoring freight service.

## Read the status {#symptoms}

| State | What to check |
| --- | --- |
| No path | Mode, link readiness and closures, approaches and the return leg |
| Waiting for cargo | Operation resource, available batch, priority and loading threshold |
| Destination full | Real free capacity, reservations and functioning outlet |
| Queue or traffic | Service berths and manoeuvring space, sidings and platform clearance |
| No assignment | Applied route, vehicle compatibility and the command outcome |

## Start with the simplest checks {#quick}

1. Unpause at ×1 and check whether the route was accepted and whether the vehicle is awaiting planned output.
2. Follow the current stop's approaches from end to end. Editing a route cannot fix a physical break.
3. If the destination is full, let an appropriate outbound vehicle clear it. Hold further deliveries to that platform.

## If throughput is low {#throughput}

Measure a repeatable trip. Long waits point to buffers, loading settings or access. Persistent lack of cargo space can justify a larger vehicle. A short route may benefit more from regular trips than a full load every time.

[New route](help:route-editor) · [Loading](help:loading-and-queues) · [Factory troubleshooting](help:factory-troubleshooting)

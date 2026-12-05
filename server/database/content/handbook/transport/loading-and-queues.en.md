# Loading and queues
<!-- synonyms: full load, percent, wait, immediate, priority, timeout -->
Choose a loading condition, set priority and clear a congested junction.

![Overview of the test network, with several service points on connected links.](media:e0bc9a09-797a-55fd-94a0-bfed57858ba9)

## Three conditions {#modes}

| Mode | When to use it |
| --- | --- |
| Full | The planned lot is worth waiting for. |
| Immediate | Turnaround matters. The vehicle takes what is currently available within the operation limit. |
| Percent | You need a middle ground. Check cargo already on board and free space. |

Where a timeout is configured, it limits the wait for the operation. Try immediate loading in a test trip to check the path. An empty trip in that test points to stock or resource selection as well as possible route issues.

## Competition {#queue}

When trips arrive together, priority, time spent waiting and available batches matter. Give precedence to a critical operation such as clearing a full station. Verify free capacity before adjusting priority.

## Recover the cycle {#recover}

Check for the right cargo and free capacity first. Then see which vehicle holds the service point, whether it transferred some goods, and whether a useful task is queued. If the recipient is full, restore outbound transport first.

[Station](help:station-yard) · [Reservations](help:stock-and-batches) · [Troubleshooting](help:freight-troubleshooting)

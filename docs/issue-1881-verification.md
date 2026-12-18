# Concurrent recalculation scheduling

Complete recalculation passes share one cancellation-aware gate per manager. This
serializes the repair cache, counters, router work budgets and obstacle updates
between passes. Different managers remain independent.

Async requests wait without occupying a worker thread and return false on cancellation.
A synchronous request runs immediately when the gate is free. When another pass is
active, it queues its work and returns without waiting, including when requested from
a routing callback. The active caller drains these requests before completing and
observes their exceptions. Each request retains its own cancellation token. One failed
request does not discard subsequent requests; multiple failures are aggregated.
Callers requiring completion should use and await the asynchronous entry point.

This is not a document lock. AddConnection, RemoveConnection and Clear can still mutate
connections and the grid concurrently with a running pass. Existing list locks and
snapshots do not serialize those mutations with route calculation; stale snapshots and
concurrent grid mutations remain possible. The gate only prevents overlapping full
recalculation passes. Routing algorithms, physical acceptance and repair budgets are
unchanged.

Deterministic tests pause a production pass inside repair, submit another request and
verify serialized execution. Synchronous requests must return while the first pass is
still paused, and callback re-entry must defer rather than nest. Other coverage includes
cancellation, exception propagation, independent managers and the linear save/reload
journey with geometry, topology, obstacle and DRC comparisons.

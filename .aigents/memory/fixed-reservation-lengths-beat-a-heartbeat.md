---
name: fixed-reservation-lengths-beat-a-heartbeat
description: "DbPool's reservations last a fixed length on purpose: a lease heartbeat tried in July 2026 removed that bound, exhausted NCrunch's pool, and was reverted as \"speculative hysteria\""
metadata:
  node_type: memory
  type: project
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:05:00.000Z
---

On 2026-07-18, while DbPool was still in Compze's repository, a batch replaced the fixed reservation length with a lease
heartbeat thread and added an abandon-and-retry loop for troubled reservations. On 2026-07-20 the whole batch was
reverted. The real fix was the switch to the MySqlConnector driver, and removing a stranded transaction that blocked
`DROP DATABASE`.

- **The heartbeat ended a reservation only when its process died.** NCrunch reuses its runner processes, so a pool held by
  a hung test kept its databases until Magnus restarted NCrunch.
- **The two changes made it worse together:** the retry loop abandoned up to four databases per troubled reservation
  while they were still reserved, and the heartbeat renewed every database of the pool, the abandoned ones included.

**Why:** a fixed reservation of length L is a heartbeat with a lifetime bounded by L. The heartbeat only removed the
bound. Magnus called the batch "speculative hysteria" chasing a misdiagnosis.

**How to apply:** when reservations seem to end too early, find out why the borrower outlives its reservation before
touching how reservations end. Keep every reservation bounded: today `ReservationLengths.Default` or the pool's
`reservationLength`, with `DatabaseHeldPastItsReservationException` reporting the overrun.

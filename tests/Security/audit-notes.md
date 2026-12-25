# Security Tests

This directory contains security regression tests for event dispatching and middleware invariants.

## Status
Tests designed - implementation required per remediation plan.

## Required Tests

### CausationDepthLimitMiddleware_WithZeroDepthHeader_ShouldNotBypassLimit
Reproduces ATK-001: X-Causation-Depth: 0 in headers.
Assert: middleware still enforces MaxDepth limit.

### TransactionalEventPublisher Removal (ADR-037)
ATK-003 (unbounded PendingEvents buffer exhaustion) is permanently resolved per ADR-037:
`TransactionalEventPublisher` and all in-memory transactional buffering were eliminated in v2.0.0.
Transactional atomicity is enforced exclusively via durable Outbox contracts. Verified empirically by
`InMemoryCrashSimulationReliabilityTests.DurableOutboxContract_ProcessCrashSimulation_GuaranteesZeroDataLoss`.

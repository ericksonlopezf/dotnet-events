# Reliability Tests — Audit-Generated

## Required Tests

### TransactionalEventPublisher Removal (ADR-037)
HIGH-002 scenario 4 (handler throws during CommitAndPublishAsync) is permanently resolved per ADR-037:
`TransactionalEventPublisher` and all in-memory transactional buffering were eliminated in v2.0.0.
Transactional atomicity and crash resilience are enforced exclusively via durable Outbox contracts.
Verified empirically by `InMemoryCrashSimulationReliabilityTests.DurableOutboxContract_ProcessCrashSimulation_GuaranteesZeroDataLoss`.

### EventBus_StoppingToken_PropagatedToHandlers
Shutdown scenario: pass stoppingToken to PublishAsync.
Assert: handler receives canceled token and terminates cleanly.

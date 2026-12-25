# Concurrency Test Artifacts & Regression Suite

## Overview
This directory indexes adversarial concurrent stress tests, thread-safety verifications, race condition probes, and transactional publisher synchronization tests for `EricksonLopez.Events`.

## Test Suites & Locations
- [ConcurrencyAndScopeTests.cs](../EricksonLopez.Events.UnitTests/Adversarial/Concurrency/ConcurrencyAndScopeTests.cs)
  - `EventBus_ConcurrentPublishers_NoRaceConditions`
  - `HandlerRegistry_ConcurrentRegistrationAndRead_ThreadSafe`
  - `EventMetadataBuilder_ConcurrentBuild_ProducesDistinctInstances`
- [Stress10kConcurrentPublishersTests.cs](../EricksonLopez.Events.UnitTests/Adversarial/Concurrency/Stress10kConcurrentPublishersTests.cs)
  - `StressTest_10000ConcurrentEvents_ZeroLostUpdates`
  - `StressTest_100Publishers_100EventsEach_BarrierSynchronized`
  - `StressTest_SequentialAndParallel_UnderHeavyContention`
- [ParallelStrategyConcurrencyAndRaceTests.cs](../EricksonLopez.Events.UnitTests/Adversarial/Concurrency/ParallelStrategyConcurrencyAndRaceTests.cs)
  - `ParallelExecutionStrategy_MaxDegreeOfParallelism_IsStrictlyRespected`
  - `ParallelExecutionStrategy_TaskSchedulerStarvation_Prevented`
- [ForensicAdversarialEvidenceTests.cs](../EricksonLopez.Events.UnitTests/ForensicAdversarialEvidenceTests.cs)
  - `EVT_CONC_002_TransactionalEventPublisher_ConcurrentCommit_IsThreadSafeAndLossless`

## Execution
```powershell
dotnet test tests/EricksonLopez.Events.UnitTests --filter "FullyQualifiedName~Concurrency"
```

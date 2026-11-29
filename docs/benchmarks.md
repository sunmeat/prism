# Benchmarks

The BenchmarkDotNet project runs the same CLR data through Prism Binary with and without Brotli and through System.Text.Json, Newtonsoft.Json, XmlSerializer, YamlDotNet, MessagePack, protobuf-net, MemoryPack, and System.Formats.Cbor. The CBOR baseline uses a purpose-built positional array encoder. The typed benchmark model supplies the attributes required by MessagePack, protobuf-net, and MemoryPack. Its setup checks full value equality for every round trip. All output sizes are UTF-8 or binary byte counts, including each codec's native metadata.

## Workloads

| Scenario | Input |
| --- | --- |
| Small | One object with a short string and three integers |
| Large | 1,000 nested objects with distinct strings |
| 100000Items | 100,000 nested objects with short numeric arrays |
| LongStrings | One long multilingual string with varied text |
| RepeatedStrings | 1,500 nested objects with repeated text |
| Numbers | 100,000 integer values |
| Deep | Twenty levels of nested objects |

Measure serialization and deserialization separately. The memory diagnoser reports managed allocations per operation. Measure encoded lengths separately from timing using the same inputs and codec settings.

```shell
dotnet run -c Release --project benchmarks/Sunmeat.Prism.Benchmarks -- --sizes
dotnet run -c Release --project benchmarks/Sunmeat.Prism.Benchmarks -- \
  --filter '*' --job short --warmupCount 1 --iterationCount 3 --iterationTime 25 --launchCount 1
```

The benchmark executable targets .NET 10. The test suite and package independently validate .NET 8–11.

## Measured results

Measured on 2026-11-29 with BenchmarkDotNet 0.15.8. The host was Debian 13 x64, Intel Xeon Platinum 8573C with three visible logical CPUs, and SDK 11.0.100. Benchmarks ran on .NET 10.0.15 with X64 RyuJIT and concurrent workstation GC.

The run executed 140 cases across seven scenarios and ten codec configurations. Each case used one launch, one warmup, and three measured iterations with a 25 ms target iteration time. Benchmarks ran at normal process priority on a shared host. These short runs describe this environment and have wide uncertainty for some cases.

| Scenario | Codec | Payload, B | Serialize, µs | Deserialize, µs | Serialize allocations, B | Deserialize allocations, B |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Small | Prism Binary | 46 | 10.43 | 10.82 | 1,640 | 1,168 |
| Small | Prism Brotli | 46 | 12.76 | 5.80 | 1,640 | 1,168 |
| Small | System.Text.Json | 59 | 1.61 | 4.14 | 400 | 696 |
| Small | MessagePack | 14 | 0.88 | 1.66 | 40 | 120 |
| 100000Items | Prism Binary | 1,675,275 | 95,495.06 | 91,386.14 | 60,768,728 | 66,173,944 |
| 100000Items | Prism Brotli | 558,766 | 110,879.03 | 91,525.25 | 59,652,216 | 66,732,960 |
| 100000Items | System.Text.Json | 6,366,717 | 89,714.06 | 60,387.37 | 6,367,056 | 22,098,144 |
| 100000Items | MessagePack | 1,671,402 | 27,699.92 | 80,676.92 | 1,671,432 | 9,600,104 |
| RepeatedStrings | Prism Binary | 76,350 | 6,228.94 | 5,233.86 | 1,164,824 | 1,190,296 |
| RepeatedStrings | Prism Brotli | 11,189 | 6,328.69 | 5,296.96 | 1,099,664 | 1,201,568 |
| RepeatedStrings | System.Text.Json | 143,716 | 2,088.83 | 5,872.79 | 144,056 | 477,616 |
| RepeatedStrings | MessagePack | 77,081 | 786.18 | 1,623.46 | 77,112 | 288,104 |

Brotli reduced the 100,000-item payload from 1,675,275 to 558,766 bytes and the repeated-string payload from 76,350 to 11,189 bytes. The small Prism payload stayed at 46 bytes. In this run, the large Prism workload had higher managed allocations than the corresponding System.Text.Json and MessagePack workloads. The CSV files record the complete timings, allocations, and sizes. [Timing and allocation CSV](benchmark-results/timings.csv) · [Payload size CSV](benchmark-results/sizes.csv)

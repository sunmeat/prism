# Testing

Test projects: Sunmeat.Prism.Tests. Run `dotnet test -c Release` from the solution root. Review [CI](../.github/workflows/ci.yml) for the actual matrix. Regression priorities: round trips, malformed payloads, custom converters and format interoperability. Use deterministic fixtures, isolated temporary resources and sanitized data. Record environment, commands and failures; keep performance tests separate in `Sunmeat.Prism.Benchmarks`.

# First NuGet publication

[Українська інструкція зі збирання та публікації](publishing.uk.md)

`Sunmeat.Prism` version `0.1.0-alpha.1` is a prerelease. The public NuGet flat-container endpoint returned HTTP 404 for this ID on 2026-11-29. That check confirms the lack of a visible package at that time. NuGet decides whether the publishing account may claim the ID during first publication.

1. Obtain the repository owner's authorization to publish. Review the CI run and the tested `.nupkg` and `.snupkg` from the Linux job's `Sunmeat.Prism-packages` artifact.
2. In the intended NuGet.org publishing account, create a Trusted Publishing policy. Use owner `sunmeat`, repository `prism`, workflow filename `publish.yml`, and environment `nuget`. Give the policy permission to publish a new package with the ID `Sunmeat.Prism`. Set the GitHub Actions variable `NUGET_USER` to the NuGet profile username. Configure required reviewers on the `nuget` environment if publication needs a second approver.
3. In GitHub Actions, open **Publish NuGet**, select `main`, and type `Sunmeat.Prism` in the confirmation input. The workflow builds and tests the four frameworks, verifies local installation, requests a short-lived OIDC publishing key, and pushes the package and adjacent symbol package.
4. After indexing, verify the package version and install it in a clean project.

```sh
dotnet add package Sunmeat.Prism --version 0.1.0-alpha.1
```

The normal CI workflow produces artifacts on pushes and pull requests and has read-only GitHub permissions. NuGet publication requires the separate manually triggered workflow. If Trusted Publishing is unavailable, use an approved package-scoped NuGet API key and supply it to `dotnet nuget push` outside the source tree. [NuGet Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)

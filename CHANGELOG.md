# Changelog

All notable changes to **StangaNetLib.Search** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]


## [1.0.2] - 2026-12-18

### Changed
- Update dependencies: `StangaNetLib.Core` 1.0.0 → 1.0.1.
- Update test dependencies and align repository tooling (EditorConfig, .gitattributes, .gitignore, Directory.Build.props).

## [1.0.1] - 2026-10-23

### Changed
- Add `net10.0` target framework alongside `net8.0` and `net9.0`.
- Require .NET SDK 10 (global.json) to multi-target `net8.0` / `net9.0` / `net10.0`; opt in Microsoft.Testing.Platform as the `dotnet test` runner.

## [1.0.0] - 2026-10-18

### Added
- Unified search abstractions `ISearchService<TDocument>` and `ISearchIndexManager`.
- In-memory backend with BM25 full-text scoring, field filters, pagination, sorting, and facets.
- `SearchSettings` and DI via `AddStangaNetLibSearch` (explicit index name or configuration).
- Dual targeting `net8.0` / `net9.0`, XML docs, symbols (`snupkg`), package icon, and MSBuild consumer metadata stamp.
- Depends on `StangaNetLib.Core` 1.0.0; Microsoft.Extensions.* pinned to 8.x.
- CI via shared StangaNet reusable workflow (push / PR / manual; publish outside PRs).

[Unreleased]: https://github.com/StangaNet/StangaNetLib.Search/compare/v1.0.2...HEAD
[1.0.2]: https://github.com/StangaNet/StangaNetLib.Search/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/StangaNet/StangaNetLib.Search/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/StangaNet/StangaNetLib.Search/releases/tag/v1.0.0

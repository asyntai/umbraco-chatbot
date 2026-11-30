# Changelog

All notable changes to this project will be documented in this file.

## [1.2.1] - 2026-11-30

### Changed
- Package metadata update for Umbraco 14, 15 and 17.

## [1.2.0] - 2026-11-30

### Added
- Pages you publish, unpublish, move or protect now reach the chatbot without waiting for the daily update.

## [1.1.3] - 2026-11-27

### Changed
- Package metadata update for Umbraco 17 and 18.

## [1.1.2] - 2026-11-27

### Changed
- Package metadata update for Umbraco 16 and 18.

## [1.1.1] - 2026-11-25

### Changed
- Package metadata now lists every supported Umbraco version (14 to 18).

## [1.1.0] - 2026-11-25

### Added
- The chatbot can now read your published pages directly, so its answers stay up to date (optional).
- Support for Umbraco 18.

### Changed
- Improvements to the plugin settings screen.

## [1.0.2] - 2026-08-03

### Fixed
- The backoffice dashboard files were missing from the NuGet package, so the
  **Settings > Asyntai AI Chatbot** section never appeared after installing.
  They now ship as static web assets and are picked up automatically.
- The widget view used by the `AsyntaiWidget` view component was not compiled
  into the assembly, so manual widget placement failed at runtime.

## [1.0.0] - 2024

### Added
- Initial release
- Backoffice dashboard for connecting to Asyntai
- Automatic widget injection middleware
- ViewComponent for manual widget placement
- TagHelper for easy template integration
- Settings persistence in App_Data
- Support for Umbraco 13+ on .NET 7 and .NET 8

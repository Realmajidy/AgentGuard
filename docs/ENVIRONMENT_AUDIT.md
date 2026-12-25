# Environment audit

The reference workspace uses a portable local toolchain directory outside Git tracking.

| Component | Observed |
|---|---|
| Operating system | Windows 11 x64, 26H2, build 26300.9974. The registry ProductName was the legacy Windows 10 Pro string. |
| .NET SDK and runtime | SDK 10.0.405 and Microsoft.NETCore.App 10.0.16 (`global.json` pins `10.0.405`) |
| Windows SDK | No standalone Windows Kits SDK registration found. Local NuGet Windows SDK BuildTools 10.0.26100.4654 and Windows SDK .NET reference 10.0.19041.57 are available. |
| WinUI | Windows App SDK component packages 2.7.2 are present in the local feed and package cache. The existing CLI scaffold built against them for win-x64. |
| Packages | Public `nuget.org` via `nuget.config` (or an optional local feed passed to `.\build.ps1 -Offline`). |
| Build and test | PowerShell, MSBuild, XAML compiler and VSTest are available in the existing environment. |

Development and verification run against disposable project-local data directories.

[Windows 11 release information](https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information)

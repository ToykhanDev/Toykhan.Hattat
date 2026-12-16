# Toykhan.Hattat.Reports

A banded report engine for [Toykhan.Hattat](https://www.nuget.org/packages/Toykhan.Hattat): a template of sections and elements,
and rows of data, become a paginated PDF document.

**Version 0.3, a first preview. The API may still change before 1.0.**

## Install

```
dotnet add package Toykhan.Hattat.Reports --prerelease
```

(`--prerelease` is needed while the version is a preview. The package depends on `Toykhan.Hattat` of the same version, and brings it.)

The template is a C# object (`ReportTemplate`). It is checked before any row is read, and every error is reported with its path
(`Sections[2].Elements[5]`) in one `ReportTemplateException`.

The guide to sections, data, groups, growth and pages is [docs/reports.md](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/reports.md).

The shop, the names and the figures in the examples of this project are invented.

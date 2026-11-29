# CalcRN

**Laboratory Workload Calculator for Windows**

Windows desktop · .NET 10 · Russian-language interface · Offline operation

CalcRN is a desktop application designed to help laboratory specialists calculate standardized workload in hours using the time norms defined in Appendix 12 to Rospotrebnadzor Order No. 368 of 10 October 2008.

Instead of manually looking up time norms, converting minutes to hours, and adding results in a spreadsheet, users select the work performed, enter the quantity, and obtain a consolidated workload calculation.

> **Development status:** The calculation engine, desktop interface, local calculation files, Excel export, and printing are implemented in source code. The verified production catalog (`catalog.json`) is not yet included in this repository. A complete, validated catalog is required for operational use.

## Features

- **Searchable work catalog** — find entries by name, source code, or section of the regulatory document.
- **Automatic calculation** — select a work item and enter a quantity; units, standard hours, row workload, and the overall total are populated automatically.
- **Range-based norms** — preserve minimum and maximum values without replacing them with an average.
- **Separate sample preparation** — account for preparation independently where the source explicitly supports the split.
- **Traceable source data** — display source codes, PDF page references, original time values, quantity bases, and applicable notes.
- **Local calculation files** — save and reopen `.calcrn` files, with support for legacy `.calcrn.json` files and recovery of the last calculation on restart.
- **Reports** — export completed calculations to `.xlsx` without requiring Microsoft Excel, or print them directly.

## How it works

1. Open the calculator and add a work item using the searchable list.
2. Select the relevant source entry, including its method or section where necessary.
3. Enter the number of units corresponding to the original quantity basis.
4. Review the calculated hours for each entry and the overall workload.
5. Save, export, or print the result.

The separate reference tab provides a read-only view of the catalog. The calculation table allows users to change the selected work and its quantity; derived fields are calculated automatically.

### Calculation example

Appendix 12, item **2.4.2.4 — petroleum products in soil**, specifies 200 minutes in total, including 60 minutes of sample preparation. Under the separate-preparation calculation rule, the remaining work accounts for 140 minutes.

| Work | Quantity | Standard hours | Workload, hours |
| :--- | ---: | ---: | ---: |
| Petroleum products (excluding sample preparation) | 3 | 2.3333 | 7 |
| Petroleum products (sample preparation) | 3 | 1 | 3 |
| **Total** | | | **10** |

Calculations use decimal minute values internally. Conversion to hours and rounding to four decimal places are performed for presentation, not before multiplication or summation. Where the source specifies a range, both endpoints are calculated separately.

## Regulatory source and data integrity

The reference document is Appendix 12, *Working Time Standards for the Main Activities in Laboratory Support*, to Order No. 368 of 10 October 2008 issued by the Federal Service for Surveillance on Consumer Rights Protection and Human Wellbeing (Rospotrebnadzor), Russian Federation.

The catalog is intended to retain the original Russian terminology, time values, quantity bases, and relevant conditions. Displayed hours and separate sample-preparation entries are derived values, not replacements for the source document. Source entries requiring clarification can be retained for reference without being selectable for calculation.

CalcRN distinguishes standardized workload from actual elapsed working time. It does not calculate staff utilization percentages and is not an official government application or an independent determination of regulatory compliance.

## Requirements

- A Windows system compatible with the targeted .NET 10 desktop runtime.
- For development: the .NET SDK version specified in [`global.json`](global.json).
- A validated `catalog.json` compatible with the application schema.

The application is designed for local operation. A database server, cloud account, or Microsoft Excel installation is not required.

## Build from source

Run the following commands in PowerShell on Windows:

```powershell
git clone https://github.com/Alexrok4834/calcrn.git
Set-Location calcrn
dotnet restore CalcRN.slnx
dotnet build CalcRN.slnx -c Release
dotnet test tests/CalcRN.Tests/CalcRN.Tests.csproj -c Release
```

To run the application with a validated catalog, place `catalog.json` in `src/CalcRN.App/` before building, then run:

```powershell
dotnet run --project src/CalcRN.App/CalcRN.App.csproj -c Release
```

The application reads the catalog from its executable directory. Without a valid catalog, workload calculation is disabled.

### Publish a self-contained Windows x64 build

```powershell
dotnet publish src/CalcRN.App/CalcRN.App.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Keep the published files together, including `catalog.json` and the applicable license notices. Launch `CalcRN.App.exe` from the output directory.

## Project structure

```text
src/
  CalcRN.App/       WPF interface, file operations, Excel export and printing
  CalcRN.Core/      Catalog validation, search and workload calculation
tests/
  CalcRN.Tests/     Automated tests for the calculation and reporting logic
```

## Technology

| Component | Technology |
| :--- | :--- |
| Language | C# |
| Runtime | .NET 10 |
| Desktop interface | WPF |
| Calculation arithmetic | Decimal |
| Catalog and calculation storage | JSON |
| Excel export | ClosedXML |
| Testing | MSTest |

## License

CalcRN's original code and project materials are subject to the commercial-use restriction and reserved rights specified in [`LICENSE`](LICENSE). Commercial use requires prior written permission from the applicable rights holder.

Third-party dependencies remain subject to their own licenses. No ownership is claimed over the official regulatory document or its normative values.

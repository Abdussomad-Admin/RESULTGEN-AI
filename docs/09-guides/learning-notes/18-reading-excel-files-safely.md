# Learning note 18: Reading Excel files safely with ClosedXML

## What it is
An `.xlsx` file is a zip file full of XML. **ClosedXML** is a free (MIT) library that lets C# read it as sheets, rows and cells.

## Why a file from a user needs care
- **It can be a trap.** A tiny zip can unpack to gigabytes. We limit the file (2 MB), the unpacked size (20 MB) and the rows (2,000).
- **Cells have types.** `05` may be a number, a date or text. We read each cell into text once, then check that text with the same
  rules as a CSV file, so both formats behave the same.
- **Formulas are not values.** Excel stores a formula and its last result. If the result is missing, the cell looks empty, and an
  empty score cell means "no score". We report an error instead of silently removing a score.

## All or nothing
The preview checks every row and lists every problem. Nothing is saved until no problem is left and the person confirms.
See [note 07](07-transactions-and-all-or-nothing-imports.md).

## Where to look
`Core/Imports/Spreadsheet.cs`, `StudentImport.cs` and `ImportTests.cs`.

## Try it yourself
Put `=10+5` in a score cell, save the file in Excel and import it. Which value is shown, and why?

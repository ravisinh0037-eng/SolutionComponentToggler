# Solution Component Toggler

[![NuGet](https://img.shields.io/nuget/v/SolutionComponentToggler?label=NuGet)](https://www.nuget.org/packages/SolutionComponentToggler)
[![Downloads](https://img.shields.io/nuget/dt/SolutionComponentToggler)](https://www.nuget.org/packages/SolutionComponentToggler)

An [XrmToolBox](https://www.xrmtoolbox.com/) tool that turns **cloud flows**, **classic workflows** and **plugin steps** ON or OFF in bulk, based on **solutions**, in Dynamics 365 / Dataverse.

Pick one or more solutions, see every component with its status, tick what you want, and switch it ON or OFF with one click. Before anything is turned OFF, the tool saves a **snapshot** of what was ON, so you can put everything back exactly as it was.

![Main window](docs/images/main-window.png)

## Why use it?

- **Data migrations and bulk imports.** Stop automations from firing while thousands of records are loaded, then turn them back ON.
- **Deployments and testing.** Get a quiet environment quickly and restore it afterwards.
- **Inventory.** See every flow, workflow and plugin step in a solution and its status, and export the list to Excel.
- **Safety.** Dry run, confirmation boxes, automatic snapshots, and a "protected environment" guard.

## Features

| Feature | Description |
|---|---|
| Solution-based loading | Load your solutions, tick one or more, and load all their cloud flows, classic workflows and plugin steps. |
| Status overview | A grid shows Solution, Type, Name, Status (green = Enabled, red = Disabled) and Component Id. |
| Filter and search | Show **All**, **Only enabled** or **Only disabled**, and search by name, solution or type. |
| Disable / Enable | Turn the ticked components OFF or ON in batches. One failure does not stop the others. |
| Snapshot | A real Disable first saves a JSON file with everything that was ON. |
| Restore snapshot | Turn ON everything that was ON in a chosen snapshot file. |
| Dry run | On by default. The tool only shows what it would do and changes nothing. |
| Protect env | For protected environments, you must type the environment name before any real change. |
| Excel export | Export the list (All / Only enabled / Only disabled) with a summary sheet and one sheet per type. |
| Per-item results | The log shows OK or FAILED, with the reason, for every component. |

## Requirements

- Windows with **XrmToolBox** installed
- A connection to a Dataverse environment
- Enough permission to update workflows and plugin steps (usually the **System Administrator** role)
- Plugin steps must be **part of a solution** to appear in the list

> **Tip:** try it in a Dev or Sandbox environment first.

## Installation

### From the XrmToolBox Tool Library

1. Open XrmToolBox and click **Tool Library**.
2. Search for **Solution Component Toggler**.
3. Tick it and click **Install**.

### Manual install

1. Download the zip from the [Releases](../../releases) page, or build the project (see "Build from source").
2. Right-click the zip, choose **Properties**, tick **Unblock** (if shown), then extract it.
3. Close XrmToolBox.
4. Copy `SolutionComponentToggler.dll` **and** the folder named `SolutionComponentToggler` into:

   ```
   %APPDATA%\MscrmTools\XrmToolBox\Plugins
   ```

5. Start XrmToolBox. The tool appears in the tool list.

## Quick start

1. Connect to an environment in XrmToolBox and open **Solution Component Toggler**.
2. Click **Test connection**. The log shows a green line with your environment name.
3. Click **Load solutions**, then tick one or more solutions.
4. Click **Load components**.
5. Keep **Dry run** ticked, tick a few components and click **Disable selected**. The log lists what would change.
6. Untick **Dry run** when you want to make real changes.

## Using the tool

### Toolbar

| Button | What it does |
|---|---|
| Test connection | Checks the connection to the environment. |
| Load solutions | Reads the visible solutions (the system solutions Default, Active and Basic are hidden). |
| Load components | Reads the cloud flows, classic workflows and plugin steps of the ticked solutions. |
| Show | Filters the grid and the Excel export: All, Only enabled, Only disabled. |
| Export to Excel | Saves the list to an `.xlsx` file. |
| Disable selected | Turns the ticked components OFF. |
| Enable selected | Turns the ticked components ON. |
| Restore snapshot | Turns ON everything that was ON in a snapshot file. |
| Dry run | Practice mode (default ON). |
| Protect env | Marks the connected environment as protected. |

### Disable

1. Load the components and tick the ones to turn OFF.
2. Click **Disable selected**. With **Dry run** ticked you only see the plan.
3. Untick **Dry run** and click again. A confirmation box shows the environment name and the counts.
4. A snapshot is saved, then the components are turned OFF. Flows and workflows go first, then plugin steps.

Components that are already disabled are skipped.

### Enable

Works the same way, without a snapshot. Plugin steps are turned ON first, then flows and workflows. Components that are already enabled are skipped.

### Snapshots and restore

- A snapshot is created only by a **real Disable**, before anything changes. If it cannot be saved, nothing is changed.
- Location: `Documents\SolutionComponentToggler\Snapshots`
- File name: `<solution or environment> - 2026-12-18 12-03 - 4 items.json`
- Content: environment name, creation time, and the id, type, name and solution of each component that was ON.
- **Restore snapshot** reads the file, checks the current state of every item, and reports how many are *to turn on*, *already on* and *not found*. It warns you if the snapshot was taken in another environment.

### Protected environments

Click **Protect env** while connected to an environment (for example Production). From then on, every real Disable, Enable or Restore in it asks you to type the environment name exactly. The list is stored per user in `Documents\SolutionComponentToggler\protected_environments.json`.

### Excel export

The workbook contains:

- **Summary**: environment, export time, filter, and Enabled / Disabled / Total counts per type
- **All Components**
- **Cloud Flows**, **Classic Workflows**, **Plugin Steps** (only for types that have items)

Status cells are colored, and each sheet has a frozen header row and a filter.

## Screenshots

| Confirmation before a real change | Excel export |
|---|---|
| ![Confirmation](docs/images/confirm.png) | ![Excel export](docs/images/excel.png) |

## How it works

| Component | Dataverse table | How it is switched |
|---|---|---|
| Cloud flow | `workflow` (category 5, definitions) | Update `statecode` / `statuscode` (Activated = 1 / 2, Draft = 0 / 1) |
| Classic workflow | `workflow` (category 0, definitions) | Same update |
| Plugin step | `sdkmessageprocessingstep` | `SetStateRequest` (Enabled = 0 / 1, Disabled = 1 / 2) |

- Components are found through `solutioncomponent` (component type 29 for workflows and flows, 92 for plugin steps).
- Changes are sent with `ExecuteMultiple` in batches of 25, with `ContinueOnError`, and the result of every item is reported.
- The tool only changes the ON/OFF state. It never edits, moves or deletes components.

## Good to know

- Turning a flow back ON does **not** replay events it missed while it was OFF.
- Scheduled flows restart their schedule when turned back ON.
- Work that is already queued is not cancelled when a component is turned OFF.
- Turning OFF plugin steps means the business logic they run is skipped.
- A flow can fail to turn ON because of a broken connection reference, an expired connection, or an owner who is disabled or unlicensed. The log shows the reason.
- Managed components may refuse changes.
- Only cloud flows, classic workflows and plugin steps are covered. Business rules, business process flows and desktop flows are not.
- Snapshots and the protected-environment list stay on your own PC.

## Build from source

Requirements: Visual Studio 2022, .NET Framework 4.8 targeting pack.

1. Clone the repository and open `SolutionComponentToggler.sln`.
2. Restore the NuGet packages (the project uses `PackageReference`). The main package is `XrmToolBoxPackage`; `ClosedXML` is used for the Excel export.
3. Build the project (Debug or Release).
4. Close XrmToolBox, then copy `SolutionComponentToggler.dll` and the supporting libraries into your XrmToolBox `Plugins` folder (see "Manual install"). A post-build event can do this for you.

Project files:

| File | Purpose |
|---|---|
| `ToggleToolPlugin.cs` | XrmToolBox entry point: name, description and tool icons |
| `ToggleToolControl.cs` | The user interface and all tool logic |
| `ExcelExporter.cs` | Creates the Excel workbook |
| `SolutionComponentToggler.nuspec` | NuGet package description |
| `.github/workflows/publish.yml` | Manual workflow that builds and publishes the package |

## Releasing a new version

1. Change the version in **both** places, so they match: *Assembly Information* (Assembly and File version) and `<version>` in the `.nuspec`. XrmToolBox uses the pattern `1.YYYY.M.revision`.
2. Commit and push to `main`.
3. In GitHub, open **Actions**, choose **Publish Solution Component Toggler**, and click **Run workflow**. Publishing starts only when you run it by hand.

## Contributing

Bug reports and ideas are welcome. Please open an [issue](../../issues) and include the tool version, what you clicked, and the text from the log. Pull requests are welcome too. Please keep them small and describe how you tested them.

## Disclaimer

This tool changes the state of automations in your environment. Test in a non-production environment first, keep your snapshots until everything is back ON, and use it at your own risk.

## License

See the [LICENSE](LICENSE) file.

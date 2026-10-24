# Cross-Environment Component Comparer for XrmToolBox

Compare **one Dynamics 365 / Power Platform component across many environments** before you deploy. See where it is the same, where it has drifted, exactly what differs, who changed it and when, and what a deployment would overwrite.

![Version groups](docs/images/1-version-groups.png)

## Why

Components drift between Dev, Test, UAT, Training, Production and client- or region-specific environments: hotfixes, local customizations, half-finished work. Promoting a solution without knowing that can silently overwrite someone's change. This tool shows the drift for one component in seconds, across any number of environments.

## What it does

- **Any of your environments**: uses the connections already saved in XrmToolBox. No extra credentials, no hard-coded environment names.
- **Your own groups**: organise environments by stage (Dev/Test/Prod), client, region or business unit. An environment can be in several groups. Groups can be exported and shared with your team.
- **Eight component types**:

  | Type | Compared |
  |---|---|
  | Form | tabs, sections, fields, controls, libraries, event handlers |
  | View | columns, filters, sort order, linked tables |
  | JavaScript web resource | functions and lines (also HTML, CSS, XML, RESX, SVG, images) |
  | Security role | every privilege and access level |
  | Command bar – classic ribbon | custom buttons, commands, enable/display rules |
  | Command bar – modern command | label, location, Power Fx / JavaScript action, visibility |
  | Plugin step | message, table, stage, mode, filtering attributes, configuration, run-as, images |
  | Workflow / process | classic workflows, actions, business rules, business process flows, cloud flows |

- **Noise removed first**: generated ids, timestamps, formatting, attribute order and other environment-specific values are ignored. Only meaningful differences count. You can adjust this under **Options**.
- **Version groups**: environments with the identical version are grouped (*Version A – Majority*, *Version B*, …), each with a short summary and its differences from the baseline.
- **Aligned / Diverged assessment** with a divergence level (low, medium, high).
- **Exact differences**: a semantic list (`+ Field new_tier`, `~ Privilege prvReadAccount: Business Unit → Organization`) and a side-by-side line view.
- **Audit**: last modified date, modified by and managed/unmanaged for each environment.
- **Deployment impact (blast radius)**: pick a source environment and see which targets would be updated, created, left unchanged, or have local changes that may be overwritten.
- **Clear error handling**: *Not found*, *No access*, *Sign-in required* and *Unreachable* are reported per environment, with guidance, and never stop the rest of the comparison.
- **Several components at once**: type a list such as `Account; Active Accounts; new_/scripts/account.js; Salesperson`. The type of each entry is detected automatically. You get one result per component and a component × environment matrix (see [below](#several-components-at-once)).
- **Export** to Excel, CSV or a printable HTML report for release reviews and change advisory boards.

| Environments | Deployment impact | Side-by-side |
|---|---|---|
| ![Environments](docs/images/2-environments.png) | ![Impact](docs/images/3-deployment-impact.png) | ![Side by side](docs/images/4-side-by-side.png) |

## Several components at once

Choose **Several components** under *1. Component*. Type the names separated by `;` or one per line, then click **Compare all**.

```
Account; Active Accounts; new_/scripts/account.js; Salesperson; Account - Credit check
```

**How the type is detected:**
- Each name is looked up (exact match) in the ticked environments, first environment first. If a name is not found there, the next environment is tried.
- The lookup covers forms, views, web resources (unique or display name), security roles, processes, plugin steps and modern commands.
- When one name matches several components, for example a main form and a quick-create form both called *Account*, the most likely one is ticked and the others are listed so you can tick them too.
- When two entries point to the same component, it is compared once.
- Entries that match nothing are reported as *not recognised*, never silently dropped.

**Optional precision:** add a type prefix and/or a table.

| You type | Meaning |
|---|---|
| `view:Active Accounts@account` | only the view of that name on the account table |
| `Account@account` | anything named Account on the account table |
| `form:`, `view:`, `js:`, `role:`, `step:`, `process:`, `modern:` | force the type |
| `ribbon:new.account.Command.Approve@account` | classic ribbon command (always needs the `ribbon:` prefix, because building a ribbon takes minutes) |

Click **Detect types** to see what will be compared before running. Results are shown in three tabs:
- **Results**: one row per component with its status, the environments where it differs, and a summary of the differences. Double-click a row for the full single-component view: version groups, side-by-side and deployment impact.
- **Environment matrix**: which version each environment has. The same letter means the same version, and green ✓ marks the baseline.
- **Components to compare**: what each entry was matched to.

| Detected types | Results | Environment matrix |
|---|---|---|
| ![Detection](docs/images/5-batch-detection.png) | ![Batch results](docs/images/6-batch-results.png) | ![Matrix](docs/images/7-batch-matrix.png) |

## Install

In XrmToolBox open **Tool Library**, search for **Cross-Environment Component Comparer** and click **Install**.

## Use

1. **Component**: choose the type, enter the table and name, or click **Search…** to find it in the first ticked environment. Alternatively choose **Several components** and type a list.
2. **Environments**: tick two or more saved connections or groups. **Add connection…** opens the XrmToolBox connection dialog.
3. Click **Compare** (or press **F5**).

Then:
- Read the banner (**ALIGNED** or **DIVERGED**).
- Look at the version groups and their differences.
- Double-click a version for the side-by-side view.
- Check **Deployment impact** before you promote.
- **Export** the result for your release documentation.

## Security and data handling

- **Read-only.** Every call goes through a wrapper that only allows read messages (`RetrieveMultiple`, `Retrieve`, `RetrieveEntityRibbon`, …). Create, update, delete and every other write are blocked in code and covered by unit tests.
- Uses your existing XrmToolBox connections and **your own permissions**. No credentials are stored by the tool. Groups only store connection names and URLs.
- **No data leaves your machine.** No telemetry, no external services. Plugin step *secure* configuration is never read.

**Permissions needed:** read access to the customization tables, which the *System Customizer* role or higher includes:
- `systemform`, `savedquery`, `webresource`
- `role`, `roleprivileges`, `privilege`
- `sdkmessageprocessingstep`
- `workflow`
- `appaction`

## Build from source

Requirements: Windows, Visual Studio 2022 or later with the *.NET desktop development* workload, and .NET Framework 4.8.

```powershell
powershell -ExecutionPolicy Bypass -File build\build.ps1          # build, test, pack (artifacts\*.nupkg)
powershell -ExecutionPolicy Bypass -File build\deploy-local.ps1   # copy into your XrmToolBox (close XrmToolBox first)
```

The tool is a single assembly with no third-party runtime dependencies. The diff engine and the Excel writer are built in, so it cannot conflict with other XrmToolBox tools.

## Contributing

Issues and pull requests are welcome. If the tool reports a difference that is really environment noise, please open an issue with the side-by-side screenshot.

## License

[MIT](LICENSE)

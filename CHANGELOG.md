# Changelog

## 1.2026.10.1
First release.
- Compare forms, views, web resources, security roles, classic ribbon and modern commands, plugin steps and processes (workflows, actions, business rules, business process flows, cloud flows) across any number of environments.
- Ignores environment noise (generated ids, timestamps, formatting, attribute order) before comparing.
- Groups environments by identical version, with an Aligned / Diverged assessment and a divergence level.
- Shows semantic differences (fields, columns, privileges, buttons, steps…), a side-by-side line view, and audit information (last modified, modified by, managed).
- Deployment impact: what deploying from one environment would update, create or overwrite in the others.
- Reports missing components, missing permissions and unreachable environments per environment, without stopping the run.
- Configurable environment groups that can be exported and shared with a team.
- Several components at once: enter a list separated by ';', with automatic type detection, optional `type:` prefixes and `@table` suffixes, duplicate detection, a results grid, a component × environment matrix and drill-down to each component.
- Export to Excel, CSV and HTML (single component or batch).
- Read-only by design: no writes, no external services, no stored credentials.

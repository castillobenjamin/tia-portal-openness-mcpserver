# TIA Portal Openness MCP Server

MCP (Model Context Protocol) server for Siemens TIA Portal Openness, plus a companion CLI for release installation and updates.

## What this repository contains

- `TiaPortalMcpServer/`: C# MCP server (target framework: `net48`) exposing TIA Portal engineering operations as MCP tools.
- `TiaPortalMcpServer.Tests/`: unit and integration tests for tool contracts and server behavior.
- `cli/`: TypeScript CLI for installing server releases and managing companion skills.

## Key capabilities

The server provides tool groups for:

- project lifecycle (`projects_create`, `projects_open`, `projects_open_with_upgrade`, `projects_save`, `projects_save_as`, `projects_close`, `projects_get_session_info`)
- hardware and device management (`devices_list`, `devices_create`, `devices_delete`, `devices_get_attributes`, `devices_set_attribute`, `devices_get_app_id`, `devices_set_app_id`, `devices_search_catalog`)
- device item management (`deviceitems_list`, `deviceitems_get_attributes`, `deviceitems_plug_move`, `deviceitems_copy`, `deviceitems_delete`, `catalog_search_device_items`)
- PLC software and block operations (`software_add_block`, `blocks_list`, `blocks_delete`, `software_get_block_hierarchy`, `software_units_list`)
- PLC software discovery (`software_paths_list` for every PLC and Software Unit in the project, `software_tree_get` for the project tree of one of them)
- Software Units: block, tag and software tools take an optional `unitName` to work inside a Software Unit instead of the device's main PLC software; `software_units_list` lists the available units
- tag and tag-table management (`tags_create`, `tags_list`, `tags_tagtable_create`, `tags_tagtable_list`, `tags_tagtable_get`, `tags_tagtable_delete`, `tags_tagtable_open_editor`, `tags_group_create`, `tags_group_list`, `tags_group_find`, `tags_group_delete`, `tags_group_system_get`, `tags_constants_user_list`, `tags_constants_system_list`)
- advanced block operations (external sources, ProDiag, UDTs, types, editor helpers — 19 tools in `BlocksTools`)
- SIMATIC SD document exchange of blocks (`blocks_export_as_documents`, `blocks_export_all_as_documents`, `blocks_import_from_documents`, `blocks_import_all_from_documents`)
- SimaticML XML exchange of blocks, PLC data types and PLC tag tables (`blocks_export_as_xml`, `blocks_export_all_as_xml`, `blocks_import_from_xml`, `blocks_import_all_from_xml`, `types_export_as_xml`, `types_export_all_as_xml`, `types_import_from_xml`, `types_import_all_from_xml`, `tags_tagtable_export`, `tags_tagtable_export_all`, `tags_tagtable_import`, `tags_tagtable_import_all`)
- `preservePath` on the exchange tools mirrors the TIA project tree (`Program blocks/...`, `PLC data types/...`, `PLC tags/...`) on export and reads it back on import
- hardware configuration export as AutomationML (`cax_export`, with an optional `normalize` for byte-identical repeat exports)
- hardware parameter snapshots for review in git (`hardware_snapshot`): F-parameters, channel settings, PROFINET timing and the other attributes the AML leaves out
- offline/offline compare with a reference project opened through the server (`projects_reference_list`, `projects_reference_open`, `projects_reference_close`, `compare_software` incl. single Software Units, `compare_hardware`), written as deterministic JSON for review in git; the tools always work on the primary project, never on a reference project. Reference projects opened in the TIA Portal UI are not visible to Openness; a project protected by user management opens after the user signs in through a window the server shows (`promptForCredentials`)
- compilation with each error and warning reported with its object path (`compilation_project`, `compilation_software` incl. single Software Units, `compilation_block`, `compilation_hmi`)
- file import and validation (`files_read_csv`, `files_read_excel`, `files_list_sheets`, `files_validate_format`, `files_get_info`)
- HMI targets (`hmi_targets_list`, `hmi_targets_get`, `hmi_targets_validate`)
- WinCC Unified HMI: screens, screen items, HMI tags (incl. export/import), connections, text lists, graphic lists, system text lists and script modules (all with export/import), plus JSON review snapshots of screens, alarms, logs, connections and runtime settings (30 `hmi_unified_*` tools)
- sampling/LLM-assisted operations (`sampling_generate_code`, `sampling_summarize_project`, `sampling_get_suggestions`)
- elicitation and utility helpers (`utilities_elicit_user_input`, `utilities_get_project_info`, `utilities_list_libraries`)

All active tools are declared in `TiaPortalMcpServer/Tools/`.

## Runtime model

- Transport: MCP over `stdio`.
- Host process: .NET console app using `Microsoft.Extensions.Hosting`.
- Tool discovery: attribute-based (`[McpServerToolType]`, `[McpServerTool]`).
- Logging: Serilog to stderr and rolling file logs in `logs\` next to the exe (for example `TiaPortalMcpServer\bin\Debug\net48\logs\`).
- TIA Portal: the server attaches to a running TIA Portal, preferring one with a project open, and looks again whenever it has no project, so a project opened in the TIA Portal user interface after the server started is found. It starts a TIA Portal without user interface only for `projects_open`, `projects_create` and the hardware catalog when none is running.

## Requirements

- Windows machine.
- Siemens TIA Portal V21 installed and licensed.
- User account in the `TIA Portal Openness Users` group.
- .NET Framework 4.8 runtime/developer pack (for building/running `net48` project).

## Build and run

From repository root:

```bash
dotnet build tia-portal-openness-mcpserver.sln
dotnet run --project TiaPortalMcpServer/TiaPortalMcpServer.csproj
```

## Test

```bash
dotnet test TiaPortalMcpServer.Tests/TiaPortalMcpServer.Tests.csproj
```

Unit tests only:

```bash
dotnet test TiaPortalMcpServer.Tests/TiaPortalMcpServer.Tests.csproj --filter "Category!=Integration"
```

Integration tests only:

```bash
dotnet test TiaPortalMcpServer.Tests/TiaPortalMcpServer.Tests.csproj --filter "Category=Integration"
```

## MCP Inspector

```bash
npx @modelcontextprotocol/inspector dotnet run --project TiaPortalMcpServer/TiaPortalMcpServer.csproj
```

## CLI quick start

The companion CLI is in `cli/` and is intended for npm/`npx` workflows.

```bash
npx @chewcw/tia-portal-openness-mcpserver install --server-version v1.0.0
```

Environment variables used by the CLI:

- `GITHUB_TOKEN` (optional): token for authenticated GitHub API access.
- `TIA_MCP_INSTALL_DIR` (optional): override default install directory.
- `TIA_MCP_AGENT_TYPE` (optional): override agent type detection.
- `TIA_MCP_SKILLS_PATH` (optional): override skills installation path.

The CLI auto-detects the agent type from `OPENCODE_SESSION_ID`, `OPENCODE_ROOT`, `CLAUDE_AGENT_METADATA_FILE`, or `CURSOR_SESSION_ID`.

See `cli/README.md` for full CLI contract and options.

## Configuration

Server configuration lives in `TiaPortalMcpServer/appsettings.json`.

Current keys include:

- `MCP:Host`, `MCP:Port` (general MCP endpoint settings)
- `FileHandling:MaxFileSizeMB`, `FileHandling:AllowedRootPaths`
- `Serilog` logging levels and sinks

## CI/build constraint

This project depends on Siemens Openness assemblies and cannot be built from public NuGet packages alone on generic hosted runners.

- The Openness assemblies (`Siemens.Engineering.Base.dll` and siblings in `PublicAPI\V21\net48`) must be resolvable via installed TIA Portal V21 or `TiaPortalLocation`.
- For CI, use a self-hosted Windows runner with TIA Portal V21 installed (or provide the required private assembly bundle).

## Repository layout

```text
.
|- TiaPortalMcpServer/          # MCP server
|- TiaPortalMcpServer.Tests/    # tests
|- cli/                         # release/install CLI
|- Taskfile.yml                 # convenience tasks (inspector/tests)
`- tia-portal-openness-mcpserver.sln
```

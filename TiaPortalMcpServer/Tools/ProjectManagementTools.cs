using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using Siemens.Engineering;
using TiaPortalMcpServer.Models;
using TiaPortalMcpServer.Services;

namespace TiaPortalMcpServer
{
    [McpServerToolType]
    public class ProjectManagementTools
    {
        private readonly ILogger<ProjectManagementTools> _logger;
        private readonly TiaPortalService _portalService;
        private readonly TiaPortalSessionManager _sessionManager;

        public ProjectManagementTools(
            ILogger<ProjectManagementTools> logger,
            TiaPortalService portalService,
            TiaPortalSessionManager sessionManager)
        {
            _logger = logger;
            _portalService = portalService;
            _sessionManager = sessionManager;
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Create a new TIA Portal project in the specified directory. If name/path are missing and client supports MCP Apps/elicitation, the server will prompt for them. Returns the project path. Prerequisites: Directory must exist, no project currently open. Note: Newly created project is automatically closed after creation; use projects_open to open it for editing.")]
        public async Task<CallToolResult> projects_create(
            McpServer server,
            [Description("Project name")] string? name,
            [Description("Path to save the project")] string? path,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation("projects_create called with name='{Name}', path='{Path}'", name, path);

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
            {
                if (server.ClientCapabilities?.Elicitation == null)
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.OperationNotSupported,
                            "Client does not support elicitation. Provide name/path or use a client with MCP Apps/elicitation support."
                        )
                    );
                }

                var schema = new ElicitRequestParams.RequestSchema();
                if (string.IsNullOrWhiteSpace(name))
                {
                    schema.Properties["name"] = new ElicitRequestParams.StringSchema
                    {
                        Description = "Project name"
                    };
                }
                if (string.IsNullOrWhiteSpace(path))
                {
                    schema.Properties["path"] = new ElicitRequestParams.StringSchema
                    {
                        Description = "Directory where the project should be created"
                    };
                }

                schema.Required = schema.Properties.Keys.ToArray();

                var response = await server.ElicitAsync(new ElicitRequestParams
                {
                    Message = "Missing required project details. Please provide the requested fields.",
                    RequestedSchema = schema
                }, cancellationToken);

                if (!string.Equals(response.Action, "accept", StringComparison.OrdinalIgnoreCase))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.UserCancelled,
                            "User cancelled or declined the request."
                        )
                    );
                }

                if (string.IsNullOrWhiteSpace(name) &&
                    response.Content != null &&
                    response.Content.TryGetValue("name", out var nameElement) &&
                    nameElement.ValueKind == JsonValueKind.String)
                {
                    name = nameElement.GetString();
                }

                if (string.IsNullOrWhiteSpace(path) &&
                    response.Content != null &&
                    response.Content.TryGetValue("path", out var pathElement) &&
                    pathElement.ValueKind == JsonValueKind.String)
                {
                    path = pathElement.GetString();
                }
            }

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
            {
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.InvalidParameter,
                        "name and path are required."
                    )
                );
            }

            try
            {
                // Validate the path exists
                if (!Directory.Exists(path))
                {
                    _logger.LogError("Directory does not exist: '{Path}'", path);
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.InvalidParameter,
                            $"Directory does not exist: '{path}'"
                        )
                    );
                }

                // Check if a project is already open
                if (_sessionManager.HasOpenProject())
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.AlreadyOpen,
                            $"A project is already open: {_sessionManager.CurrentProjectPath}. Close it first."
                        )
                    );
                }

                _logger.LogDebug("Creating project '{Name}' at path '{Path}'...", name, path);

                var portal = _portalService.GetOrCreatePortalInstance();
                if (portal == null)
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.TiaError,
                            "TIA Portal instance is not available."
                        )
                    );
                }
                var project = portal.Projects.Create(new DirectoryInfo(path), name);

                _logger.LogDebug("Saving project...");
                project.Save();

                var projectPath = project.Path.FullName;

                // Close the newly created project so it can be opened via open_project
                _logger.LogDebug("Closing newly created project...");
                project.Close();

                _logger.LogInformation("Project '{ProjectName}' created successfully at '{ProjectPath}'", name, projectPath);

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = name,
                        projectPath = projectPath,
                        message = $"Project '{name}' created successfully at '{projectPath}'. Use open_project to open it."
                    })
                );
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error creating project '{Name}' at path '{Path}'", name, path);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ComError,
                        $"COM error creating project: {comEx.Message}",
                        comEx.ToString()
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating project '{Name}' at path '{Path}'", name, path);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error creating project: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Open an existing TIA Portal project file for editing. If projectPath is missing and client supports MCP Apps/elicitation, the server will prompt for it. Returns project metadata including name, path, and version. Prerequisites: Project file must exist, no other project currently open. Use this before any device, block, or tag operations. Supports .ap18, .ap17, .ap16 formats.")]
        public async Task<CallToolResult> projects_open(
            McpServer server,
            [Description("Path to the project file (.ap18, .ap17, etc.)")] string? projectPath,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation("projects_open called with projectPath='{ProjectPath}'", projectPath);

            if (string.IsNullOrWhiteSpace(projectPath))
            {
                if (server.ClientCapabilities?.Elicitation == null)
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.OperationNotSupported,
                            "Client does not support elicitation. Provide projectPath or use a client with MCP Apps/elicitation support."
                        )
                    );
                }

                var schema = new ElicitRequestParams.RequestSchema
                {
                    Properties =
                    {
                        ["projectPath"] = new ElicitRequestParams.StringSchema
                        {
                            Description = "Full path to the .apXX project file"
                        }
                    },
                    Required = new[] { "projectPath" }
                };

                var response = await server.ElicitAsync(new ElicitRequestParams
                {
                    Message = "Project path is required to open a TIA Portal project. Please provide the full file path.",
                    RequestedSchema = schema
                }, cancellationToken);

                if (!string.Equals(response.Action, "accept", StringComparison.OrdinalIgnoreCase))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.UserCancelled,
                            "User cancelled or declined the request."
                        )
                    );
                }

                if (response.Content != null &&
                    response.Content.TryGetValue("projectPath", out var projectPathElement) &&
                    projectPathElement.ValueKind == JsonValueKind.String)
                {
                    projectPath = projectPathElement.GetString();
                }

                if (string.IsNullOrWhiteSpace(projectPath))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.InvalidParameter,
                            "Project path was not provided."
                        )
                    );
                }
            }

            try
            {
                if (!File.Exists(projectPath))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.ProjectNotFound,
                            $"Project file not found: {projectPath}"
                        )
                    );
                }

                if (projectPath is not string resolvedProjectPath || string.IsNullOrWhiteSpace(resolvedProjectPath))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.InvalidParameter,
                            "Project path was not provided."
                        )
                    );
                }

                var project = _sessionManager.OpenProject(resolvedProjectPath);

                _logger.LogInformation("Project opened successfully: {ProjectName}", project.Name);

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = project.Name,
                        projectPath = projectPath,
                        version = project.Version?.ToString(),
                        message = $"Project '{project.Name}' opened successfully"
                    })
                );
            }
            catch (InvalidOperationException opEx) when (opEx.Message.Contains("already open"))
            {
                _logger.LogWarning("Attempted to open project while one is already open");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.AlreadyOpen,
                        opEx.Message
                    )
                );
            }
            catch (FileNotFoundException fnfEx)
            {
                _logger.LogError(fnfEx, "Project file not found: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ProjectNotFound,
                        fnfEx.Message
                    )
                );
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error opening project: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ComError,
                        $"COM error opening project: {comEx.Message}",
                        comEx.ToString()
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error opening project: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error opening project: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Open an existing TIA Portal project file and automatically upgrade it to the current TIA Portal version if needed. Use this when opening projects created in older TIA Portal versions. Returns upgraded project metadata. Prerequisites: Project file must exist, no other project currently open. Warning: Upgrade is permanent; backup project first.")]
        public CallToolResult projects_open_with_upgrade(
            [Description("Path to the project file (.ap18, .ap17, etc.)")] string projectPath)
        {
            _logger.LogInformation("projects_open_with_upgrade called with projectPath='{ProjectPath}'", projectPath);

            try
            {
                if (!File.Exists(projectPath))
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.ProjectNotFound,
                            $"Project file not found: {projectPath}"
                        )
                    );
                }

                var project = _sessionManager.OpenProjectWithUpgrade(projectPath);

                _logger.LogInformation("Project opened with upgrade successfully: {ProjectName}", project.Name);

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = project.Name,
                        projectPath = projectPath,
                        version = project.Version?.ToString(),
                        message = $"Project '{project.Name}' opened with upgrade successfully"
                    })
                );
            }
            catch (InvalidOperationException opEx) when (opEx.Message.Contains("already open"))
            {
                _logger.LogWarning("Attempted to open project while one is already open");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.AlreadyOpen,
                        opEx.Message
                    )
                );
            }
            catch (FileNotFoundException fnfEx)
            {
                _logger.LogError(fnfEx, "Project file not found: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ProjectNotFound,
                        fnfEx.Message
                    )
                );
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error opening project with upgrade: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ComError,
                        $"COM error opening project with upgrade: {comEx.Message}",
                        comEx.ToString()
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error opening project with upgrade: {ProjectPath}", projectPath);
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error opening project with upgrade: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Save all changes to the currently open TIA Portal project. Returns confirmation with project name. Prerequisites: A project must be open. Best practice: Call this after making modifications (adding blocks, tags, devices) to persist changes before closing or compiling.")]
        public CallToolResult projects_save()
        {
            _logger.LogInformation("projects_save called");

            try
            {
                if (!_sessionManager.HasOpenProject())
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.NoProject,
                            "No project is currently open. Use projects_open first."
                        )
                    );
                }

                _sessionManager.SaveCurrentProject();

                var projectName = _sessionManager.CurrentProject?.Name;
                _logger.LogInformation("Project saved successfully: {ProjectName}", projectName);

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = projectName,
                        message = $"Project '{projectName}' saved successfully"
                    })
                );
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error saving project");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ComError,
                        $"COM error saving project: {comEx.Message}",
                        comEx.ToString()
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving project");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error saving project: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Save the open project with all changes to a new location (TIA Portal 'Save as'). TIA Portal continues with the project at the new location; the original stays as it was last saved. Returns the old and new project paths. Prerequisites: A project must be open; targetDirectory must not exist yet or be empty, and its parent directory must exist. Use dryRun=true to check the target without saving.")]
        public CallToolResult projects_save_as(
            [Description("Directory for the saved copy, e.g. 'C:\\Projects\\Line_v2'. Must not exist yet or be empty")] string targetDirectory,
            [Description("If true, only check the target directory without saving")] bool dryRun = false)
        {
            _logger.LogInformation("projects_save_as called with targetDirectory='{TargetDirectory}', dryRun={DryRun}", targetDirectory, dryRun);

            try
            {
                var project = _sessionManager.CurrentProject;
                if (project == null)
                {
                    return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.NoProject, "No project is currently open. Use projects_open first."));
                }

                if (!ProjectPaths.TryValidateSaveAsTarget(targetDirectory, out var fullTarget, out var targetError))
                {
                    return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.InvalidParameter, targetError));
                }

                var previousPath = project.Path.FullName;
                if (dryRun)
                {
                    return McpToolResults.From(ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = project.Name,
                        previousPath,
                        targetDirectory = fullTarget,
                        dryRun = true,
                        message = $"Project '{project.Name}' can be saved to '{fullTarget}'"
                    }));
                }

                var newPath = _sessionManager.SaveCurrentProjectAs(fullTarget);
                return McpToolResults.From(ToolResponse<object>.CreateSuccess(new
                {
                    projectName = project.Name,
                    previousPath,
                    projectPath = newPath,
                    message = $"Project '{project.Name}' saved to '{fullTarget}'"
                }));
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error saving project as '{TargetDirectory}'", targetDirectory);
                return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.ComError, $"COM error saving project: {comEx.Message}", comEx.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving project as '{TargetDirectory}'", targetDirectory);
                return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.TiaError, $"Error saving project: {ex.Message}", ex.ToString()));
            }
        }

        [McpServerTool(Destructive = true, OpenWorld = true), Description("Close the currently open TIA Portal project and release resources. Returns confirmation with closed project name. Prerequisites: A project must be open. Note: Unsaved changes will be lost unless projects_save was called first. Recommended before opening a different project.")]
        public CallToolResult projects_close()
        {
            _logger.LogInformation("projects_close called");

            try
            {
                if (!_sessionManager.HasOpenProject())
                {
                    return McpToolResults.From(
                        ToolResponse<object>.CreateError(
                            ErrorCodes.NoProject,
                            "No project is currently open"
                        )
                    );
                }

                var projectName = _sessionManager.CurrentProject?.Name;
                _sessionManager.CloseCurrentProject();

                _logger.LogInformation("Project closed successfully: {ProjectName}", projectName);

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        projectName = projectName,
                        message = $"Project '{projectName}' closed successfully"
                    })
                );
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error closing project");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.ComError,
                        $"COM error closing project: {comEx.Message}",
                        comEx.ToString()
                    )
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing project");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error closing project: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(ReadOnly = true, Idempotent = true, OpenWorld = true), Description("Retrieve current TIA Portal session information: whether a project is open, the name and path of the project the tools work on (always the primary project, never a reference project), the portal instance status, and openProjects: every project open in the attached TIA Portal with its name, path, role (primary, secondary or unknown) and whether the tools use it. No prerequisites. Use this to check session state before performing operations that require an open project.")]
        public CallToolResult projects_get_session_info()
        {
            _logger.LogInformation("projects_get_session_info called");

            try
            {
                var (hasProject, projectName, projectPath) = _sessionManager.GetSessionInfo();

                var openProjects = new List<OpenProjectInfo>();
                foreach (var entry in _portalService.GetOpenProjects())
                {
                    openProjects.Add(new OpenProjectInfo
                    {
                        Name = entry.Info.Name,
                        Path = entry.Info.Path,
                        Role = entry.Info.IsPrimary == true ? "primary" : entry.Info.IsPrimary == false ? "secondary" : "unknown",
                        UsedByTools = projectPath != null && ProjectSelection.SamePath(entry.Info.Path, projectPath)
                    });
                }

                return McpToolResults.From(
                    ToolResponse<object>.CreateSuccess(new
                    {
                        hasOpenProject = hasProject,
                        projectName = projectName,
                        projectPath = projectPath,
                        portalActive = _portalService.IsPortalActive,
                        openProjects = openProjects
                    })
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session info");
                return McpToolResults.From(
                    ToolResponse<object>.CreateError(
                        ErrorCodes.TiaError,
                        $"Error getting session info: {ex.Message}",
                        ex.ToString()
                    )
                );
            }
        }

        [McpServerTool(ReadOnly = true, Idempotent = true, OpenWorld = true), Description("List the secondary projects open in the attached TIA Portal (opened with projects_reference_open) with name, path and devices; each device with its group path, PLC software and Software Units. Reference projects opened in the TIA Portal user interface are not visible to Openness and are not listed. Use a returned path or name as referenceProjectPath in compare_software and compare_hardware. Nothing is changed. Prerequisites: Project must be open.")]
        public CallToolResult projects_reference_list()
        {
            _logger.LogInformation("projects_reference_list called");
            try
            {
                var primary = _sessionManager.CurrentProject;
                if (primary == null)
                {
                    return McpToolResults.From(ToolResponse<List<ReferenceProjectInfo>>.CreateError(ErrorCodes.NoProject, "No project is currently open. Use projects_open first."));
                }

                var primaryPath = _sessionManager.CurrentProjectPath;
                var references = new List<ReferenceProjectInfo>();
                foreach (var entry in _portalService.GetOpenProjects())
                {
                    if (entry.Info.IsPrimary == true || ProjectSelection.SamePath(entry.Info.Path, primaryPath))
                    {
                        continue;
                    }

                    references.Add(DescribeReference(entry.Project, entry.Info));
                }

                return McpToolResults.From(ToolResponse<List<ReferenceProjectInfo>>.CreateSuccess(references));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in projects_reference_list");
                return McpToolResults.From(ToolResponse<List<ReferenceProjectInfo>>.CreateError(ErrorCodes.TiaError, $"Error: {ex.Message}", ex.ToString()));
            }
        }

        [McpServerTool(Destructive = false, OpenWorld = true), Description("Open a project as a reference (secondary, read-only) project next to the open primary project, for compare_software and compare_hardware. Never opens it as the primary project, never starts TIA Portal and never saves. This is the only way to get a reference project the compare tools can use: reference projects opened in the TIA Portal user interface are not visible to Openness. " + ProjectSelection.ProtectedProjectNote + " The sign-in window waits at most " + SignInTimeoutText + " and is shown again (up to " + SignInAttemptsText + " times) when TIA Portal rejects the sign-in; the tool call waits meanwhile. Returns the project with its devices. Prerequisites: a primary project must be open; the project file must exist.")]
        public CallToolResult projects_reference_open(
            [Description("Full path of the project file, e.g. 'C:\\Projects\\Line\\Line.ap21'")] string projectPath,
            [Description("If true and the project is protected by user management, show a sign-in window on this computer for the user to enter user name and password. If false, a protected project is refused")] bool promptForCredentials = false)
        {
            _logger.LogInformation("projects_reference_open called with projectPath='{ProjectPath}', promptForCredentials={Prompt}", projectPath, promptForCredentials);
            UmacSignIn? signIn = null;
            try
            {
                var primary = _sessionManager.CurrentProject;
                if (primary == null)
                {
                    return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.NoProject, "No primary project is open. A reference project can only be opened next to one."));
                }

                if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
                {
                    return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.InvalidParameter, $"Project file '{projectPath}' does not exist"));
                }

                if (ProjectSelection.SamePath(projectPath, _sessionManager.CurrentProjectPath))
                {
                    return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.InvalidParameter, $"'{projectPath}' is the primary project"));
                }

                foreach (var entry in _portalService.GetOpenProjects())
                {
                    if (ProjectSelection.SamePath(entry.Info.Path, projectPath))
                    {
                        if (entry.Info.IsPrimary == true)
                        {
                            return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.InvalidParameter, $"'{projectPath}' is the primary project"));
                        }

                        var already = DescribeReference(entry.Project, entry.Info);
                        already.Messages = new List<string> { "The project was already open as a reference project." };
                        return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateSuccess(already));
                    }
                }

                var fullPath = Path.GetFullPath(projectPath);
                UmacDelegate? umacDelegate = null;
                if (promptForCredentials)
                {
                    signIn = new UmacSignIn(Path.GetFileNameWithoutExtension(fullPath), SignInTimeout, SignInAttempts, _logger);
                    umacDelegate = signIn.Supply;
                }

                var opened = _portalService.OpenSecondaryProject(fullPath, umacDelegate);
                if (opened.IsPrimary)
                {
                    // Must not happen with ProjectOpenMode.Secondary; never leave a second primary project behind.
                    _logger.LogError("TIA Portal opened '{ProjectPath}' as primary project although secondary was requested", projectPath);
                    return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.TiaError, $"TIA Portal opened '{projectPath}' as primary project. Close it in TIA Portal without saving."));
                }

                var info = DescribeReference(opened, new ProjectCandidate(opened.Name, opened.Path.FullName, false));
                if (signIn != null)
                {
                    var messages = info.Messages ?? new List<string>();
                    messages.Insert(0, signIn.Requests > 0
                        ? "Signed in through the sign-in window."
                        : "The project is not protected; no sign-in was needed.");
                    info.Messages = messages;
                }

                return McpToolResults.From(ToolResponse<ReferenceProjectInfo>.CreateSuccess(info));
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error in projects_reference_open");
                return McpToolResults.From(SignInError(signIn) ?? ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.ComError, $"COM error: {comEx.Message}", comEx.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in projects_reference_open");
                var hint = promptForCredentials
                    ? "TIA Portal did not accept the user name and password, or the user has no right to open the project."
                    : "If the project is protected, call again with promptForCredentials=true to sign in through a window on this computer.";
                return McpToolResults.From(SignInError(signIn) ?? ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.TiaError, $"Error opening reference project: {ex.Message} {hint}", ex.ToString()));
            }
        }

        private const int SignInAttempts = 3;
        private const string SignInAttemptsText = "3";
        private const string SignInTimeoutText = "3 minutes";
        private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(3);

        /// <summary>
        /// The error for an open that failed because the user did not sign in, or null when the sign-in is not the reason.
        /// </summary>
        private static ToolResponse<ReferenceProjectInfo>? SignInError(UmacSignIn? signIn)
        {
            if (signIn == null || signIn.Requests == 0)
            {
                return null;
            }

            switch (signIn.LastOutcome)
            {
                case SignInOutcome.Cancelled:
                    return ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.UserCancelled, "The sign-in was cancelled. Nothing was opened.");
                case SignInOutcome.TimedOut:
                    return ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.UserCancelled, $"Nobody signed in within {SignInTimeoutText}. Nothing was opened.");
                case SignInOutcome.Failed:
                    return ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.TiaError, $"The sign-in window could not be shown: {signIn.LastError}. Nothing was opened.");
                default:
                    return signIn.AttemptsExhausted
                        ? ToolResponse<ReferenceProjectInfo>.CreateError(ErrorCodes.TiaError, $"TIA Portal rejected the sign-in {SignInAttemptsText} times. Nothing was opened.")
                        : null;
            }
        }

        [McpServerTool(Destructive = false, OpenWorld = true), Description("Close a reference (secondary) project without saving. Refuses the primary project and any project TIA Portal does not report as secondary, so it can never close the project you work in. Prerequisites: the project must be open as a reference project; see projects_reference_list.")]
        public CallToolResult projects_reference_close(
            [Description("The reference project: its project file path, project directory or name, as projects_reference_list shows it")] string referenceProjectPath)
        {
            _logger.LogInformation("projects_reference_close called with referenceProjectPath='{Reference}'", referenceProjectPath);
            try
            {
                var primary = _sessionManager.CurrentProject;
                var reference = _portalService.FindReferenceProject(primary, referenceProjectPath, out var errorCode, out var errorMessage);
                if (reference == null)
                {
                    return McpToolResults.From(ToolResponse<object>.CreateError(errorCode, errorMessage));
                }

                if (reference.IsPrimary || primary == null || ProjectSelection.SamePath(reference.Path.FullName, _sessionManager.CurrentProjectPath))
                {
                    return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.InvalidParameter, $"'{reference.Path.FullName}' is not a reference project next to the open primary project; it was not closed."));
                }

                var name = reference.Name;
                var path = reference.Path.FullName;
                reference.Close();
                _logger.LogInformation("Reference project '{ProjectName}' closed", name);
                return McpToolResults.From(ToolResponse<object>.CreateSuccess(new { closed = true, name, path }));
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error in projects_reference_close");
                return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.ComError, $"COM error: {comEx.Message}", comEx.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in projects_reference_close");
                return McpToolResults.From(ToolResponse<object>.CreateError(ErrorCodes.TiaError, $"Error closing reference project: {ex.Message}", ex.ToString()));
            }
        }

        private ReferenceProjectInfo DescribeReference(Project project, ProjectCandidate info)
        {
            var result = new ReferenceProjectInfo
            {
                Name = info.Name,
                Path = info.Path,
                Role = info.IsPrimary == false ? "secondary" : "unknown"
            };

            var messages = new List<string>();
            foreach (var entry in _portalService.GetDevicesWithGroupPaths(project))
            {
                var device = new ReferenceDeviceInfo { Name = entry.Device.Name, GroupPath = entry.GroupPath };
                try
                {
                    var software = _portalService.GetPlcSoftware(entry.Device);
                    if (software != null)
                    {
                        device.PlcSoftware = software.Name;
                        foreach (var unit in _portalService.GetSoftwareUnits(software) ?? new List<Siemens.Engineering.SW.Units.PlcUnitBase>())
                        {
                            device.SoftwareUnits.Add(unit.Name);
                        }
                    }
                }
                catch (Exception ex)
                {
                    messages.Add($"Device '{entry.Device.Name}': {ex.Message}");
                }

                result.Devices.Add(device);
            }

            result.Messages = messages.Count > 0 ? messages : null;
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using TiaPortalMcpServer.Models;
using TiaPortalMcpServer.Services;

namespace TiaPortalMcpServer
{
    /// <summary>
    /// Offline/offline compare of the open (primary) project with a reference project open in the same TIA Portal,
    /// written as text files for review in git.
    /// </summary>
    [McpServerToolType]
    public class CompareTools
    {
        private const int MaxListed = 200;
        private const int UnitSearchDepth = 4;
        private const int MaxVisitedReported = 50;

        private const string FileFormatDescription = "The file is JSON with one line per element: path (names joined with '/'), state, left (name in the open project), right (name in the reference project) and detail (TIA Portal's detailed information). A folder whose contents are identical is one line without its contents. Siblings are sorted by name, there are no timestamps, and the file is UTF-8 without BOM with LF line endings, so the same compare gives the same bytes; an unchanged file is not rewritten. States: ObjectsIdentical, ObjectsDifferent, LeftMissing (only in the reference project), RightMissing (only in the open project), FolderContentsIdentical, FolderContentsDifferent, FolderContainsDifferencesOwnStateDifferent, FolderContentEqualOwnStateDifferent, CompareIrrelevant.";

        private readonly ILogger<CompareTools> _logger;
        private readonly TiaPortalSessionManager _sessionManager;

        public CompareTools(ILogger<CompareTools> logger, TiaPortalSessionManager sessionManager)
        {
            _logger = logger;
            _sessionManager = sessionManager;
        }

        [McpServerTool(ReadOnly = true, Idempotent = true, OpenWorld = true), Description("Compare the PLC software of a device in the open project with the same device in a reference project, like TIA Portal's offline/offline compare, and write the result to <exportPath>\\<fileName>. The reference project must already be open in the same TIA Portal as a reference (secondary) project, for example through Reference projects > Open reference project; see projects_reference_list. Left is the open project, right the reference project. With unitName, only that Software Unit's part of the result is written. If the reference device does not exist or has no PLC software, the result is one RightMissing element. " + FileFormatDescription + " Returns counts per state and the paths that differ or are missing on either side (at most 200 per list; the file has all). Neither project is changed. Prerequisites: Project must be open, device must have PLC software, exportPath must exist.")]
        public CallToolResult compare_software(
            [Description("Device name in the open project")] string deviceName,
            [Description("The reference project: its project file path, project directory or name, as projects_reference_list shows it")] string referenceProjectPath,
            [Description("Directory to write the result file to")] string exportPath,
            [Description("File name of the result, without directory. Default: <device>[_<unit>]_vs_<reference project>.software.json. '.json' is added when there is no extension")] string fileName = "",
            [Description("Device name in the reference project. Leave empty for the same name as deviceName")] string referenceDeviceName = "",
            [Description("Software Unit name. Leave empty for the device's main PLC software.")] string unitName = "")
        {
            _logger.LogInformation("compare_software called with deviceName='{DeviceName}', unitName='{UnitName}', referenceProjectPath='{Reference}', referenceDeviceName='{ReferenceDevice}', exportPath='{ExportPath}', fileName='{FileName}'", deviceName, unitName, referenceProjectPath, referenceDeviceName, exportPath, fileName);
            try
            {
                return McpToolResults.From(CompareSoftware(deviceName, (unitName ?? string.Empty).Trim(), referenceProjectPath, (referenceDeviceName ?? string.Empty).Trim(), exportPath, fileName));
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error in compare_software");
                return McpToolResults.From(ToolResponse<CompareSummary>.CreateError(ErrorCodes.ComError, $"COM error: {comEx.Message}", comEx.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in compare_software");
                return McpToolResults.From(ToolResponse<CompareSummary>.CreateError(ErrorCodes.TiaError, $"Error: {ex.Message}", ex.ToString()));
            }
        }

        [McpServerTool(ReadOnly = true, Idempotent = true, OpenWorld = true), Description("Compare the hardware of a device in the open project (the device with its modules, interfaces and their properties) with the same device in a reference project, like TIA Portal's offline/offline compare, and write the result to <exportPath>\\<fileName>. The reference project must already be open in the same TIA Portal as a reference (secondary) project; see projects_reference_list. Left is the open project, right the reference project. If the reference project has no such device, the result is one RightMissing element. " + FileFormatDescription + " Returns counts per state and the paths that differ or are missing on either side (at most 200 per list; the file has all). Neither project is changed. Prerequisites: Project must be open, device must exist, exportPath must exist.")]
        public CallToolResult compare_hardware(
            [Description("Device name in the open project")] string deviceName,
            [Description("The reference project: its project file path, project directory or name, as projects_reference_list shows it")] string referenceProjectPath,
            [Description("Directory to write the result file to")] string exportPath,
            [Description("File name of the result, without directory. Default: <device>_vs_<reference project>.hardware.json. '.json' is added when there is no extension")] string fileName = "",
            [Description("Device name in the reference project. Leave empty for the same name as deviceName")] string referenceDeviceName = "")
        {
            _logger.LogInformation("compare_hardware called with deviceName='{DeviceName}', referenceProjectPath='{Reference}', referenceDeviceName='{ReferenceDevice}', exportPath='{ExportPath}', fileName='{FileName}'", deviceName, referenceProjectPath, referenceDeviceName, exportPath, fileName);
            try
            {
                return McpToolResults.From(CompareHardware(deviceName, referenceProjectPath, (referenceDeviceName ?? string.Empty).Trim(), exportPath, fileName));
            }
            catch (COMException comEx)
            {
                _logger.LogError(comEx, "COM error in compare_hardware");
                return McpToolResults.From(ToolResponse<CompareSummary>.CreateError(ErrorCodes.ComError, $"COM error: {comEx.Message}", comEx.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in compare_hardware");
                return McpToolResults.From(ToolResponse<CompareSummary>.CreateError(ErrorCodes.TiaError, $"Error: {ex.Message}", ex.ToString()));
            }
        }

        private ToolResponse<CompareSummary> CompareSoftware(string deviceName, string unitName, string referenceProjectPath, string referenceDeviceName, string exportPath, string? fileName)
        {
            if (!TryPrepare(deviceName, referenceProjectPath, exportPath, out var project, out var reference, out var error))
            {
                return error!;
            }

            var portal = _sessionManager.PortalService;
            var scope = portal.ResolvePlcScope(project!, deviceName, unitName, out var scopeErrorCode, out var scopeError);
            if (scope == null)
            {
                return ToolResponse<CompareSummary>.CreateError(scopeErrorCode, scopeError);
            }

            var rightDeviceName = referenceDeviceName.Length > 0 ? referenceDeviceName : deviceName;
            var unit = unitName.Length > 0 ? unitName : null;
            var left = new CompareSide { Project = project!.Name, Device = deviceName, Unit = unit };
            var right = new CompareSide { Project = reference!.Name, Device = rightDeviceName, Unit = unit };

            var defaultName = ExchangePaths.ToFileName(deviceName) + (unit != null ? "_" + ExchangePaths.ToFileName(unit) : string.Empty) + "_vs_" + ExchangePaths.ToFileName(reference.Name) + ".software.json";
            if (!TryResolveFile(exportPath, fileName, defaultName, out var filePath, out var fileError))
            {
                return ToolResponse<CompareSummary>.CreateError(ErrorCodes.InvalidParameter, fileError);
            }

            var messages = new List<string>();
            var rightDevice = portal.FindDevice(reference, rightDeviceName);
            var rightSoftware = rightDevice == null ? null : portal.GetPlcSoftware(rightDevice);
            CompareNode root;
            var parentPath = string.Empty;
            if (rightSoftware == null)
            {
                var reason = rightDevice == null
                    ? $"Device '{rightDeviceName}' does not exist in reference project '{reference.Name}'."
                    : $"Device '{rightDeviceName}' in reference project '{reference.Name}' has no PLC software.";
                messages.Add(reason);
                root = new CompareNode(unit ?? scope.Software.Name, string.Empty, CompareReport.RightMissing, reason);
            }
            else
            {
                _logger.LogInformation("Comparing PLC software of '{Device}' with '{ReferenceDevice}' in reference project '{Reference}'", deviceName, rightDeviceName, reference.Name);
                var result = scope.Software.CompareTo(rightSoftware);
                var rootElement = result.RootElement;
                if (unit == null)
                {
                    root = CompareResultReader.Read(rootElement);
                }
                else
                {
                    var visited = new List<string>();
                    var found = CompareResultReader.FindByName(rootElement, unit, UnitSearchDepth, visited);
                    if (found.Element == null)
                    {
                        return ToolResponse<CompareSummary>.CreateError(
                            ErrorCodes.SoftwareUnitNotFound,
                            $"Software Unit '{unit}' does not appear in the compare result of '{deviceName}'. Elements looked at: " +
                            string.Join(", ", visited.Take(MaxVisitedReported)) + (visited.Count > MaxVisitedReported ? ", ..." : string.Empty));
                    }

                    root = CompareResultReader.Read(found.Element);
                    parentPath = found.ParentPath;
                }
            }

            return Write("software", left, right, root, parentPath, filePath, messages);
        }

        private ToolResponse<CompareSummary> CompareHardware(string deviceName, string referenceProjectPath, string referenceDeviceName, string exportPath, string? fileName)
        {
            if (!TryPrepare(deviceName, referenceProjectPath, exportPath, out var project, out var reference, out var error))
            {
                return error!;
            }

            var portal = _sessionManager.PortalService;
            var leftDevice = portal.FindDevice(project!, deviceName);
            if (leftDevice == null)
            {
                return ToolResponse<CompareSummary>.CreateError(ErrorCodes.DeviceNotFound, $"Device '{deviceName}' not found");
            }

            var rightDeviceName = referenceDeviceName.Length > 0 ? referenceDeviceName : deviceName;
            var left = new CompareSide { Project = project!.Name, Device = deviceName };
            var right = new CompareSide { Project = reference!.Name, Device = rightDeviceName };

            var defaultName = ExchangePaths.ToFileName(deviceName) + "_vs_" + ExchangePaths.ToFileName(reference.Name) + ".hardware.json";
            if (!TryResolveFile(exportPath, fileName, defaultName, out var filePath, out var fileError))
            {
                return ToolResponse<CompareSummary>.CreateError(ErrorCodes.InvalidParameter, fileError);
            }

            var messages = new List<string>();
            var rightDevice = portal.FindDevice(reference, rightDeviceName);
            CompareNode root;
            if (rightDevice == null)
            {
                var reason = $"Device '{rightDeviceName}' does not exist in reference project '{reference.Name}'.";
                messages.Add(reason);
                root = new CompareNode(deviceName, string.Empty, CompareReport.RightMissing, reason);
            }
            else
            {
                _logger.LogInformation("Comparing hardware of '{Device}' with '{ReferenceDevice}' in reference project '{Reference}'", deviceName, rightDeviceName, reference.Name);
                root = CompareResultReader.Read(leftDevice.CompareTo(rightDevice).RootElement);
            }

            return Write("hardware", left, right, root, string.Empty, filePath, messages);
        }

        /// <summary>
        /// Checks the open project, the reference project and the export directory.
        /// </summary>
        private bool TryPrepare(string deviceName, string referenceProjectPath, string exportPath, out Project? project, out Project? reference, out ToolResponse<CompareSummary>? error)
        {
            reference = null;
            error = null;
            project = _sessionManager.CurrentProject;
            if (project == null)
            {
                error = ToolResponse<CompareSummary>.CreateError(ErrorCodes.NoProject, "No project is currently open. Use projects_open first.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(deviceName))
            {
                error = ToolResponse<CompareSummary>.CreateError(ErrorCodes.InvalidParameter, "deviceName is required");
                return false;
            }

            if (string.IsNullOrWhiteSpace(referenceProjectPath))
            {
                error = ToolResponse<CompareSummary>.CreateError(ErrorCodes.InvalidParameter, "referenceProjectPath is required");
                return false;
            }

            if (string.IsNullOrWhiteSpace(exportPath) || !Directory.Exists(exportPath))
            {
                error = ToolResponse<CompareSummary>.CreateError(ErrorCodes.InvalidParameter, $"Export directory '{exportPath}' does not exist");
                return false;
            }

            reference = _sessionManager.PortalService.FindReferenceProject(project, referenceProjectPath, out var errorCode, out var errorMessage);
            if (reference == null)
            {
                error = ToolResponse<CompareSummary>.CreateError(errorCode, errorMessage);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Resolves the result file: a bare file name inside the export directory, '.json' added when it has no extension.
        /// </summary>
        internal static bool TryResolveFile(string exportPath, string? fileName, string defaultName, out string filePath, out string error)
        {
            filePath = string.Empty;
            error = string.Empty;
            var name = string.IsNullOrWhiteSpace(fileName) ? defaultName : fileName!.Trim();
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
            {
                error = $"fileName '{name}' must be a file name without directory";
                return false;
            }

            if (Path.GetExtension(name).Length == 0)
            {
                name += ".json";
            }

            filePath = Path.Combine(Path.GetFullPath(exportPath), name);
            return true;
        }

        private ToolResponse<CompareSummary> Write(string kind, CompareSide left, CompareSide right, CompareNode root, string parentPath, string filePath, List<string> messages)
        {
            var (content, summary) = CompareReport.Build(kind, left, right, root, parentPath, MaxListed);
            summary.File = filePath;
            summary.Written = HmiSnapshotSerializer.WriteIfChanged(filePath, content);
            summary.Messages = messages.Count > 0 ? messages : null;
            _logger.LogInformation("Compare result written to {File} ({Written})", filePath, summary.Written ? "changed" : "unchanged");
            return ToolResponse<CompareSummary>.CreateSuccess(summary);
        }
    }
}

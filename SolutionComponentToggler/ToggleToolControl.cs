using McTools.Xrm.Connection;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;
// 'Label' exists in both System.Windows.Forms and Microsoft.Xrm.Sdk: use the WinForms one
using Label = System.Windows.Forms.Label;

namespace SolutionComponentToggler
{
    /// <summary>
    /// Ready-made UI. The whole layout is built in code (BuildUi), so the designer file can stay empty.
    ///
    /// Layout
    ///   Toolbar  : Test | Load solutions | Load components | Filter | Export Excel | Disable | Enable | Restore | Dry run
    ///   Left     : solution checklist with search + Select all / none
    ///   Right    : component grid (checkbox, Solution, Type, Name, Status, Id) with search + select all
    ///   Bottom   : log window
    ///   Status   : row / selected counters
    ///
    /// Buttons marked "STEP n" are placeholders - replace the body with the real logic in that step.
    /// </summary>
    public partial class ToggleToolControl : PluginControlBase, IGitHubPlugin
    {
        public string RepositoryName => "SolutionComponentToggler";
        public string UserName => "ravisinh0037-eng";
        // ---------- toolbar ----------
        private ToolStrip toolStrip;
        private ToolStripButton tsbTest, tsbLoadSolutions, tsbLoadComponents, tsbExport,
                                tsbDisable, tsbEnable, tsbRestore, tsbDryRun, tsbProtect;
        private ToolStripComboBox cmbFilter;

        // ---------- left: solutions ----------
        private TextBox txtSolutionSearch;
        private CheckedListBox clbSolutions;
        private Label lblSolutionCount;
        private readonly List<SolutionListItem> allSolutions = new List<SolutionListItem>();
        private bool suppressItemCheck;

        // ---------- right: components ----------
        private TextBox txtGridSearch;
        private CheckBox chkSelectAll;
        private Label lblGridCount;
        private DataGridView grid;
        private DataGridViewCheckBoxColumn colSelect;
        private DataGridViewTextBoxColumn colSolution, colType, colName, colStatus, colId;

        // ---------- bottom ----------
        private RichTextBox txtLog;
        private StatusStrip statusStrip;
        private ToolStripStatusLabel lblStatus;

        // Small item class for the solution list (private, so it never clashes with your model classes)
        private class SolutionListItem
        {
            public Guid Id;
            public string FriendlyName;
            public string UniqueName;
            public bool IsManaged;
            public bool Checked;
            public override string ToString()
            {
                return FriendlyName + "  (" + UniqueName + ")" + (IsManaged ? "  [managed]" : "");
            }
        }

        // One row of loaded component data (flow, classic workflow or plugin step)
        private class ComponentInfo
        {
            public Guid Id;
            public string Name;
            public string Type;       // CloudFlow | ClassicWorkflow | PluginStep
            public string Solution;
            public bool IsOn;
        }

        // Everything loaded for the ticked solutions (the grid shows this list after the "Show" filter)
        private readonly List<ComponentInfo> loadedComponents = new List<ComponentInfo>();

        public ToggleToolControl()
        {
            InitializeComponent();
            BuildUi();
            LoadProtected();
        }

        // =====================================================================
        //  UI BUILD
        // =====================================================================
        private void BuildUi()
        {
            SuspendLayout();
            Font = new Font("Segoe UI", 9F);
            var bold = new Font("Segoe UI", 9F, FontStyle.Bold);

            // ----- main containers -----
            var outer = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            var inner = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            outer.Panel1.Controls.Add(inner);

            // ----- LEFT: solutions -----
            clbSolutions = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
            clbSolutions.ItemCheck += (s, e) =>
            {
                if (suppressItemCheck) return;
                var item = clbSolutions.Items[e.Index] as SolutionListItem;
                if (item != null) item.Checked = e.NewValue == CheckState.Checked;
            };

            var leftButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(2) };
            var btnSolAll = new Button { Text = "Select all", AutoSize = true };
            var btnSolNone = new Button { Text = "Select none", AutoSize = true };
            lblSolutionCount = new Label { AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
            btnSolAll.Click += (s, e) => SetVisibleSolutionsChecked(true);
            btnSolNone.Click += (s, e) => SetVisibleSolutionsChecked(false);
            leftButtons.Controls.AddRange(new Control[] { btnSolAll, btnSolNone, lblSolutionCount });

            txtSolutionSearch = new TextBox { Dock = DockStyle.Top };
            txtSolutionSearch.TextChanged += (s, e) => RefreshSolutionList();

            var leftHeader = new Label
            {
                Text = "1. Solutions  (type below to filter)",
                Dock = DockStyle.Top,
                Height = 24,
                Font = bold,
                TextAlign = ContentAlignment.MiddleLeft
            };

            // docking order: Fill first, then Bottom, then Top (last added = outermost top)
            inner.Panel1.Controls.Add(clbSolutions);
            inner.Panel1.Controls.Add(leftButtons);
            inner.Panel1.Controls.Add(txtSolutionSearch);
            inner.Panel1.Controls.Add(leftHeader);

            // ----- RIGHT: components grid -----
            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            };

            colSelect = new DataGridViewCheckBoxColumn { HeaderText = "", Width = 30, Name = "colSelect" };
            colSolution = new DataGridViewTextBoxColumn { HeaderText = "Solution", Width = 170, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colType = new DataGridViewTextBoxColumn { HeaderText = "Type", Width = 110, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colName = new DataGridViewTextBoxColumn { HeaderText = "Name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 100, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colStatus = new DataGridViewTextBoxColumn { HeaderText = "Status", Width = 80, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colId = new DataGridViewTextBoxColumn { HeaderText = "Component Id", Width = 250, ReadOnly = true };
            grid.Columns.AddRange(colSelect, colSolution, colType, colName, colStatus, colId);

            // commit checkbox clicks immediately so counters update
            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += (s, e) => { if (e.ColumnIndex == colSelect.Index) UpdateCounts(); };

            // colour the Status cell
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex != colStatus.Index) return;
                string v = Convert.ToString(e.Value);
                if (v == "Enabled") { e.CellStyle.BackColor = Color.FromArgb(198, 239, 206); e.CellStyle.ForeColor = Color.Black; }
                else if (v == "Disabled") { e.CellStyle.BackColor = Color.FromArgb(255, 199, 206); e.CellStyle.ForeColor = Color.Black; }
            };

            // grid top bar
            var gridBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(2), WrapContents = false };
            chkSelectAll = new CheckBox { Text = "Select all (visible)", AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
            chkSelectAll.CheckedChanged += (s, e) => SetVisibleRowsSelected(chkSelectAll.Checked);
            var lblSearch = new Label { Text = "Search:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
            txtGridSearch = new TextBox { Width = 220 };
            txtGridSearch.TextChanged += (s, e) => ApplyGridSearch();
            lblGridCount = new Label { AutoSize = true, Padding = new Padding(12, 6, 0, 0) };
            gridBar.Controls.AddRange(new Control[] { chkSelectAll, lblSearch, txtGridSearch, lblGridCount });

            var rightHeader = new Label
            {
                Text = "2. Components in the selected solutions",
                Dock = DockStyle.Top,
                Height = 24,
                Font = bold,
                TextAlign = ContentAlignment.MiddleLeft
            };

            inner.Panel2.Controls.Add(grid);
            inner.Panel2.Controls.Add(gridBar);
            inner.Panel2.Controls.Add(rightHeader);

            // ----- BOTTOM: log -----
            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Consolas", 8.5F),
                BorderStyle = BorderStyle.None
            };
            var logHeader = new Label
            {
                Text = "3. Log / results",
                Dock = DockStyle.Top,
                Height = 22,
                Font = bold,
                TextAlign = ContentAlignment.MiddleLeft
            };
            outer.Panel2.Controls.Add(txtLog);
            outer.Panel2.Controls.Add(logHeader);

            // ----- STATUS BAR -----
            statusStrip = new StatusStrip();
            lblStatus = new ToolStripStatusLabel("Not connected");
            statusStrip.Items.Add(lblStatus);

            // ----- TOOLBAR -----
            BuildToolbar();

            // Fill first, then Bottom, then Top
            Controls.Add(outer);
            Controls.Add(statusStrip);
            Controls.Add(toolStrip);

            // splitter positions after the control has a real size
            Load += (s, e) =>
            {
                try
                {
                    inner.SplitterDistance = Math.Max(200, inner.Width / 3);
                    outer.SplitterDistance = Math.Max(150, outer.Height - 170);
                }
                catch { /* ignore if the window is tiny */ }
            };

            ResumeLayout(true);
            UpdateCounts();
            UpdateSolutionCount();
            Log("Tool ready. Connect to an environment, then click 'Test connection'.");
        }

        private void BuildToolbar()
        {
            toolStrip = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };

            tsbTest = new ToolStripButton("Test connection");
            tsbLoadSolutions = new ToolStripButton("Load solutions");
            tsbLoadComponents = new ToolStripButton("Load components");

            cmbFilter = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            cmbFilter.Items.AddRange(new object[] { "All", "Only enabled", "Only disabled" });
            cmbFilter.SelectedIndex = 0;
            cmbFilter.SelectedIndexChanged += (s, e) => RebindGrid();

            tsbExport = new ToolStripButton("Export to Excel");
            tsbDisable = new ToolStripButton("Disable selected") { ForeColor = Color.Firebrick };
            tsbEnable = new ToolStripButton("Enable selected") { ForeColor = Color.DarkGreen };
            tsbRestore = new ToolStripButton("Restore snapshot");
            tsbDryRun = new ToolStripButton("Dry run") { CheckOnClick = true, Checked = true };
            tsbProtect = new ToolStripButton("Protect env") { CheckOnClick = true, ToolTipText = "Require typing the environment name before any real change" };
            tsbProtect.Click += (s, e) => ToggleProtect();

            tsbTest.Click += (s, e) => ExecuteMethod(TestConnection);
            tsbLoadSolutions.Click += (s, e) => ExecuteMethod(LoadSolutionsClicked);
            tsbLoadComponents.Click += (s, e) => ExecuteMethod(LoadComponentsClicked);
            tsbExport.Click += (s, e) => ExportClicked();
            tsbDisable.Click += (s, e) => ApplyClicked(false);
            tsbEnable.Click += (s, e) => ApplyClicked(true);
            tsbRestore.Click += (s, e) => RestoreClicked();

            toolStrip.Items.AddRange(new ToolStripItem[]
            {
                tsbTest, new ToolStripSeparator(),
                tsbLoadSolutions, tsbLoadComponents,
                new ToolStripLabel("  Show:"), cmbFilter,
                new ToolStripSeparator(),
                tsbExport, new ToolStripSeparator(),
                tsbDisable, tsbEnable, tsbRestore, new ToolStripSeparator(),
                tsbDryRun, tsbProtect
            });
        }

        // =====================================================================
        //  BUTTON HANDLERS
        // =====================================================================

        // ---- STEP 1 (working): checks the connection ----
        private void TestConnection()
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Checking connection...",
                Work = (worker, args) =>
                {
                    args.Result = (WhoAmIResponse)Service.Execute(new WhoAmIRequest());
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Connection test FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    var r = (WhoAmIResponse)args.Result;
                    Log("Connected to " + ConnectionDetail?.OrganizationFriendlyName + "  |  UserId: " + r.UserId, Color.DarkGreen);
                    SetStatus("Connected to " + ConnectionDetail?.OrganizationFriendlyName);
                }
            });
        }

        // ---- STEP 2 (real): loads the solutions from Dataverse ----
        private void LoadSolutionsClicked()
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Loading solutions...",
                Work = (worker, args) =>
                {
                    var qe = new QueryExpression("solution")
                    {
                        ColumnSet = new ColumnSet("solutionid", "friendlyname", "uniquename", "ismanaged")
                    };
                    qe.Criteria.AddCondition("isvisible", ConditionOperator.Equal, true);
                    // hide the system solutions that contain everything
                    qe.Criteria.AddCondition("uniquename", ConditionOperator.NotIn, "Default", "Active", "Basic");
                    qe.AddOrder("friendlyname", OrderType.Ascending);

                    args.Result = RetrieveAll(qe);
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Loading solutions FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    var list = (List<Entity>)args.Result;
                    allSolutions.Clear();
                    foreach (var sol in list)
                    {
                        allSolutions.Add(new SolutionListItem
                        {
                            Id = sol.Id,
                            FriendlyName = sol.GetAttributeValue<string>("friendlyname"),
                            UniqueName = sol.GetAttributeValue<string>("uniquename"),
                            IsManaged = sol.GetAttributeValue<bool>("ismanaged")
                        });
                    }
                    RefreshSolutionList();
                    Log("Loaded " + allSolutions.Count + " solution(s).", Color.DarkGreen);
                }
            });
        }

        // ---- STEP 3 (real): loads cloud flows, classic workflows and plugin steps of the ticked solutions ----
        private void LoadComponentsClicked()
        {
            if (allSolutions.Count == 0)
            {
                MessageBox.Show("Click 'Load solutions' first.", "Load components", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var solutionIds = GetCheckedSolutionIds();
            if (solutionIds.Count == 0)
            {
                MessageBox.Show("Tick at least one solution on the left.", "Load components", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Loading components...",
                Work = (worker, args) =>
                {
                    var found = new List<ComponentInfo>();

                    // ----- cloud flows (category 5) + classic workflows (category 0), component type 29 -----
                    var wf = new QueryExpression("workflow")
                    {
                        ColumnSet = new ColumnSet("workflowid", "name", "category", "statecode")
                    };
                    wf.Criteria.AddCondition("type", ConditionOperator.Equal, 1);          // definitions only (not activations/templates)
                    wf.Criteria.AddCondition("category", ConditionOperator.In, 0, 5);
                    AddSolutionLink(wf, "workflowid", 29, solutionIds);

                    foreach (var row in RetrieveAll(wf))
                    {
                        int category = row.GetAttributeValue<OptionSetValue>("category").Value;
                        found.Add(new ComponentInfo
                        {
                            Id = row.Id,
                            Name = row.GetAttributeValue<string>("name"),
                            Type = category == 5 ? "CloudFlow" : "ClassicWorkflow",
                            Solution = GetSolutionName(row),
                            IsOn = row.GetAttributeValue<OptionSetValue>("statecode").Value == 1   // 1 = Activated
                        });
                    }

                    // ----- plugin steps, component type 92 -----
                    var st = new QueryExpression("sdkmessageprocessingstep")
                    {
                        ColumnSet = new ColumnSet("sdkmessageprocessingstepid", "name", "statecode")
                    };
                    AddSolutionLink(st, "sdkmessageprocessingstepid", 92, solutionIds);

                    foreach (var row in RetrieveAll(st))
                    {
                        found.Add(new ComponentInfo
                        {
                            Id = row.Id,
                            Name = row.GetAttributeValue<string>("name"),
                            Type = "PluginStep",
                            Solution = GetSolutionName(row),
                            IsOn = row.GetAttributeValue<OptionSetValue>("statecode").Value == 0   // 0 = Enabled
                        });
                    }

                    // a component can sit in several ticked solutions: one row, all solution names
                    args.Result = found.GroupBy(x => x.Id).Select(g =>
                    {
                        var first = g.First();
                        first.Solution = string.Join(", ",
                            g.Select(x => x.Solution).Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n));
                        return first;
                    }).ToList();
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Loading components FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    loadedComponents.Clear();
                    loadedComponents.AddRange((List<ComponentInfo>)args.Result);
                    RebindGrid();

                    Log("Loaded " + loadedComponents.Count + " component(s): " +
                        loadedComponents.Count(x => x.Type == "CloudFlow") + " cloud flows, " +
                        loadedComponents.Count(x => x.Type == "ClassicWorkflow") + " classic workflows, " +
                        loadedComponents.Count(x => x.Type == "PluginStep") + " plugin steps.", Color.DarkGreen);
                }
            });
        }

        // ---- query helpers ----

        /// <summary>Links a table to solutioncomponent + solution, limited to the given solutions.</summary>
        private void AddSolutionLink(QueryExpression qe, string idField, int componentType, List<Guid> solutionIds)
        {
            var sc = qe.AddLink("solutioncomponent", idField, "objectid");
            sc.LinkCriteria.AddCondition("componenttype", ConditionOperator.Equal, componentType);

            var sol = sc.AddLink("solution", "solutionid", "solutionid");
            sol.EntityAlias = "sol";
            sol.Columns = new ColumnSet("friendlyname");
            sol.LinkCriteria.AddCondition("solutionid", ConditionOperator.In, solutionIds.Cast<object>().ToArray());
        }

        private static string GetSolutionName(Entity row)
        {
            var aliased = row.GetAttributeValue<AliasedValue>("sol.friendlyname");
            return aliased == null ? "" : Convert.ToString(aliased.Value);
        }

        /// <summary>Runs a query and follows the paging cookie until every row is returned.</summary>
        private List<Entity> RetrieveAll(QueryExpression qe)
        {
            var result = new List<Entity>();
            qe.PageInfo = new PagingInfo { Count = 500, PageNumber = 1 };

            EntityCollection page;
            do
            {
                page = Service.RetrieveMultiple(qe);
                result.AddRange(page.Entities);
                qe.PageInfo.PageNumber++;
                qe.PageInfo.PagingCookie = page.PagingCookie;
            } while (page.MoreRecords);

            return result;
        }

        /// <summary>Fills the grid from loadedComponents, applying the "Show" filter.</summary>
        private void RebindGrid()
        {
            IEnumerable<ComponentInfo> rows = loadedComponents;
            if (cmbFilter.SelectedIndex == 1) rows = rows.Where(x => x.IsOn);        // Only enabled
            else if (cmbFilter.SelectedIndex == 2) rows = rows.Where(x => !x.IsOn);  // Only disabled

            grid.Rows.Clear();
            foreach (var c in rows.OrderBy(x => x.Solution).ThenBy(x => x.Type).ThenBy(x => x.Name))
                AddGridRow(c.Solution, c.Type, c.Name, c.IsOn ? "Enabled" : "Disabled", c.Id);

            chkSelectAll.Checked = false;
            ApplyGridSearch();
        }

        // ---- STEP 4 (real): Excel export of the loaded components, using the "Show" filter ----
        private void ExportClicked()
        {
            if (loadedComponents.Count == 0)
            {
                MessageBox.Show("Load components first (tick solutions, then click 'Load components').",
                    "Export to Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // same filter as the grid: All / Only enabled / Only disabled
            IEnumerable<ComponentInfo> source = loadedComponents;
            if (cmbFilter.SelectedIndex == 1) source = source.Where(x => x.IsOn);
            else if (cmbFilter.SelectedIndex == 2) source = source.Where(x => !x.IsOn);

            var items = source.Select(c => new ExportItem
            {
                Solution = c.Solution,
                Type = c.Type,
                Name = c.Name,
                Status = c.IsOn ? "Enabled" : "Disabled",
                Id = c.Id.ToString(),
                IsOn = c.IsOn
            }).ToList();

            if (items.Count == 0)
            {
                MessageBox.Show("Nothing to export for the filter '" + cmbFilter.Text + "'.",
                    "Export to Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string env = ConnectionDetail?.OrganizationFriendlyName ?? "environment";
            string safeEnv = string.Concat(env.Where(ch => !System.IO.Path.GetInvalidFileNameChars().Contains(ch)));
            string filterText = cmbFilter.Text;

            var dlg = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = "Components_" + safeEnv + "_" + filterText.Replace(" ", "") + "_" +
                           DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx"
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            string path = dlg.FileName;

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Creating Excel file...",
                Work = (worker, args) =>
                {
                    ExcelExporter.Write(path, env, filterText, items);
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Excel export FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    Log("Exported " + items.Count + " item(s) [" + filterText + "] to " + path, Color.DarkGreen);
                    if (MessageBox.Show("Exported " + items.Count + " item(s).\nOpen the file now?", "Done",
                            MessageBoxButtons.YesNo) == DialogResult.Yes)
                    {
                        System.Diagnostics.Process.Start(path);
                    }
                }
            });
        }

        // ---- STEP 5 (real): disable / enable the ticked components ----
        private const int BatchSize = 25;

        private class ToggleResult
        {
            public ComponentInfo Item;
            public bool Success;
            public string Error;
        }

        private void ApplyClicked(bool enable)
        {
            string action = enable ? "Enable" : "Disable";
            var selectedIds = new HashSet<Guid>(GetSelectedRowIds());

            if (selectedIds.Count == 0)
            {
                MessageBox.Show("Tick at least one component in the grid.", action,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // only the items that really need to change (skip the ones already in the target state)
            var picked = loadedComponents.Where(c => selectedIds.Contains(c.Id)).ToList();
            var todo = picked.Where(c => c.IsOn != enable).ToList();
            int skipped = picked.Count - todo.Count;

            if (todo.Count == 0)
            {
                MessageBox.Show("All " + picked.Count + " ticked component(s) are already " +
                    (enable ? "enabled" : "disabled") + ". Nothing to do.", action,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string env = ConnectionDetail?.OrganizationFriendlyName ?? "(not connected)";
            string summary =
                todo.Count(x => x.Type == "CloudFlow") + " cloud flow(s), " +
                todo.Count(x => x.Type == "ClassicWorkflow") + " classic workflow(s), " +
                todo.Count(x => x.Type == "PluginStep") + " plugin step(s)";

            // ----- dry run: only show what would happen -----
            if (tsbDryRun.Checked)
            {
                Log("[dry run] Would " + action.ToLower() + " " + todo.Count + " component(s) in " + env + ": " + summary, Color.DarkOrange);
                foreach (var c in todo)
                    Log("      " + c.Type + "  |  " + c.Name);
                if (skipped > 0)
                    Log("      (" + skipped + " ticked item(s) already in the target state would be skipped)", Color.DarkOrange);

                MessageBox.Show("DRY RUN - nothing was changed.\n\n" + action + " would affect " + todo.Count +
                    " component(s):\n" + summary + "\n\nUntick 'Dry run' in the toolbar to do it for real.",
                    "Dry run", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // ----- confirmation -----
            string question = action + " " + todo.Count + " component(s) in:\n\n" + env + "\n\n" + summary;
            if (skipped > 0)
                question += "\n\n(" + skipped + " ticked item(s) are already " + (enable ? "enabled" : "disabled") + " and will be skipped)";
            if (!enable)
                question += "\n\nA snapshot of what is ON now will be saved first, so you can restore it later.";

            if (MessageBox.Show(question, "Confirm " + action, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            if (!ConfirmProtected(env, action, todo.Count)) return;

            // ----- snapshot before disabling -----
            if (!enable)
            {
                try
                {
                    string file = SaveSnapshot(env, todo);
                    Log("Snapshot saved: " + file, Color.DarkBlue);
                }
                catch (Exception ex)
                {
                    Log("Snapshot FAILED, nothing was changed: " + ex.Message, Color.Firebrick);
                    MessageBox.Show("Could not save the snapshot, so nothing was changed.\n\n" + ex.Message,
                        "Snapshot failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            // ----- do the work in the background -----
            WorkAsync(new WorkAsyncInfo
            {
                Message = action + "ing " + todo.Count + " component(s)...",
                Work = (worker, args) =>
                {
                    args.Result = ToggleComponents(todo, enable, worker);
                },
                ProgressChanged = a =>
                {
                    SetWorkingMessage(Convert.ToString(a.UserState));
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log(action + " FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    var results = (List<ToggleResult>)args.Result;
                    int ok = 0, failed = 0;

                    foreach (var r in results)
                    {
                        if (r.Success)
                        {
                            ok++;
                            r.Item.IsOn = enable;   // keep the cached list in sync
                            Log("OK      " + r.Item.Type + "  |  " + r.Item.Name, Color.DarkGreen);
                        }
                        else
                        {
                            failed++;
                            Log("FAILED  " + r.Item.Type + "  |  " + r.Item.Name + "  |  " + r.Error, Color.Firebrick);
                        }
                    }

                    Log(action + " finished: " + ok + " succeeded, " + failed + " failed.",
                        failed == 0 ? Color.DarkGreen : Color.Firebrick);

                    RebindGrid();

                    if (failed > 0)
                    {
                        MessageBox.Show(failed + " component(s) failed. See the log for the reason of each one.\n\n" +
                            "Cloud flows that will not turn on usually have a broken connection reference, " +
                            "or an owner who is disabled or has no licence.",
                            action + " finished with errors", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            });
        }

        /// <summary>
        /// Enable: plugin steps first, then flows/workflows. Disable: flows/workflows first, then plugin steps.
        /// Runs in batches with ContinueOnError, and returns one result per component.
        /// </summary>
        private List<ToggleResult> ToggleComponents(List<ComponentInfo> items, bool enable,
            System.ComponentModel.BackgroundWorker worker)
        {
            var results = new List<ToggleResult>();
            var flows = items.Where(x => x.Type != "PluginStep").ToList();
            var steps = items.Where(x => x.Type == "PluginStep").ToList();
            var groups = enable ? new[] { steps, flows } : new[] { flows, steps };

            int done = 0;
            foreach (var group in groups)
            {
                for (int i = 0; i < group.Count; i += BatchSize)
                {
                    var chunk = group.Skip(i).Take(BatchSize).ToList();

                    var multi = new ExecuteMultipleRequest
                    {
                        Settings = new ExecuteMultipleSettings { ContinueOnError = true, ReturnResponses = true },
                        Requests = new OrganizationRequestCollection()
                    };
                    foreach (var c in chunk)
                        multi.Requests.Add(BuildToggleRequest(c, enable));

                    ExecuteMultipleResponse resp = null;
                    string batchError = null;
                    try
                    {
                        resp = (ExecuteMultipleResponse)Service.Execute(multi);
                    }
                    catch (Exception ex)
                    {
                        batchError = ex.Message;
                    }

                    for (int idx = 0; idx < chunk.Count; idx++)
                    {
                        if (batchError != null)
                        {
                            results.Add(new ToggleResult { Item = chunk[idx], Success = false, Error = batchError });
                            continue;
                        }

                        var item = resp.Responses.FirstOrDefault(x => x.RequestIndex == idx);
                        results.Add(new ToggleResult
                        {
                            Item = chunk[idx],
                            Success = item != null && item.Fault == null,
                            Error = item?.Fault?.Message ?? (item == null ? "No response returned" : null)
                        });
                    }

                    done += chunk.Count;
                    worker.ReportProgress(done * 100 / items.Count,
                        (enable ? "Enabling " : "Disabling ") + done + " of " + items.Count + "...");
                }
            }
            return results;
        }

        private static OrganizationRequest BuildToggleRequest(ComponentInfo c, bool enable)
        {
            if (c.Type == "PluginStep")
            {
                return new SetStateRequest
                {
                    EntityMoniker = new EntityReference("sdkmessageprocessingstep", c.Id),
                    State = new OptionSetValue(enable ? 0 : 1),    // 0 = Enabled, 1 = Disabled
                    Status = new OptionSetValue(enable ? 1 : 2)
                };
            }

            // cloud flow or classic workflow
            var wf = new Entity("workflow", c.Id);
            wf["statecode"] = new OptionSetValue(enable ? 1 : 0);   // 1 = Activated, 0 = Draft
            wf["statuscode"] = new OptionSetValue(enable ? 2 : 1);  // 2 = Activated, 1 = Draft
            return new UpdateRequest { Target = wf };
        }

        // ---- snapshot (JSON) of what was ON before a disable ----
        private static string SafeFileName(string text)
        {
            var bad = System.IO.Path.GetInvalidFileNameChars();
            return string.Concat((text ?? "environment").Where(ch => !bad.Contains(ch)));
        }

        private string SaveSnapshot(string env, List<ComponentInfo> items)
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SolutionComponentToggler", "Snapshots");
            System.IO.Directory.CreateDirectory(dir);

            // simple, readable name: "<solution or environment> - 2026-12-18 12-03 - 4 items.json"
            var solutionNames = items.Select(c => c.Solution).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            string prefix = solutionNames.Count == 1 ? solutionNames[0] : env;
            string baseName = SafeFileName(prefix) + " - " + DateTime.Now.ToString("yyyy-MM-dd HH-mm") + " - " +
                              items.Count + (items.Count == 1 ? " item" : " items");

            string file = System.IO.Path.Combine(dir, baseName + ".json");
            int copy = 2;
            while (System.IO.File.Exists(file))   // two snapshots in the same minute: add (2), (3)...
            {
                file = System.IO.Path.Combine(dir, baseName + " (" + copy + ").json");
                copy++;
            }

            var snapshot = new
            {
                Version = 1,
                EnvironmentName = env,
                CreatedUtc = DateTime.UtcNow,
                Items = items.Select(c => new
                {
                    Id = c.Id,
                    Type = c.Type,
                    Name = c.Name,
                    Solution = c.Solution
                }).ToList()
            };

            System.IO.File.WriteAllText(file,
                Newtonsoft.Json.JsonConvert.SerializeObject(snapshot, Newtonsoft.Json.Formatting.Indented));
            return file;
        }

        // ---- STEP 6 (real): restore a snapshot = turn ON everything that was ON when the snapshot was taken ----
        private class SnapshotEntry
        {
            public Guid Id;
            public string Type;
            public string Name;
            public string Solution;
        }

        private class SnapshotFile
        {
            public int Version;
            public string EnvironmentName;
            public DateTime CreatedUtc;
            public List<SnapshotEntry> Items;
        }

        private void RestoreClicked()
        {
            ExecuteMethod(RestoreFromSnapshot);   // makes sure a connection exists
        }

        private void RestoreFromSnapshot()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string dir = System.IO.Path.Combine(docs, "SolutionComponentToggler", "Snapshots");

            var dlg = new OpenFileDialog
            {
                Title = "Select a snapshot to restore",
                Filter = "Snapshot (*.json)|*.json",
                InitialDirectory = System.IO.Directory.Exists(dir) ? dir : docs
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            SnapshotFile snap;
            try
            {
                snap = Newtonsoft.Json.JsonConvert.DeserializeObject<SnapshotFile>(System.IO.File.ReadAllText(dlg.FileName));
            }
            catch (Exception ex)
            {
                Log("Could not read the snapshot: " + ex.Message, Color.Firebrick);
                MessageBox.Show("This file is not a valid snapshot.\n\n" + ex.Message, "Restore snapshot",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (snap == null || snap.Items == null || snap.Items.Count == 0)
            {
                MessageBox.Show("The snapshot is empty.", "Restore snapshot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string env = ConnectionDetail?.OrganizationFriendlyName ?? "(not connected)";
            if (!string.Equals(snap.EnvironmentName, env, StringComparison.OrdinalIgnoreCase))
            {
                var warn = MessageBox.Show(
                    "This snapshot was taken in:\n   " + snap.EnvironmentName + "\n\nYou are connected to:\n   " + env +
                    "\n\nComponent ids differ between environments, so most items will probably not be found.\n\nContinue anyway?",
                    "Different environment", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (warn != DialogResult.Yes) return;
            }

            string fileName = dlg.FileName;

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Checking the current state of " + snap.Items.Count + " component(s)...",
                Work = (worker, args) =>
                {
                    args.Result = LoadCurrentState(snap.Items);
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Restore check FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    ContinueRestore(snap, (List<ComponentInfo>)args.Result, env, fileName);
                }
            });
        }

        /// <summary>Reads the current on/off state of every component in the snapshot.</summary>
        private List<ComponentInfo> LoadCurrentState(List<SnapshotEntry> entries)
        {
            var found = new List<ComponentInfo>();

            foreach (string table in new[] { "workflow", "sdkmessageprocessingstep" })
            {
                bool isStep = table == "sdkmessageprocessingstep";
                string idField = isStep ? "sdkmessageprocessingstepid" : "workflowid";

                var ids = entries.Where(x => (x.Type == "PluginStep") == isStep)
                                 .Select(x => x.Id).Distinct().ToList();

                for (int i = 0; i < ids.Count; i += 200)
                {
                    var chunk = ids.Skip(i).Take(200).Cast<object>().ToArray();

                    var qe = new QueryExpression(table) { ColumnSet = new ColumnSet(idField, "name", "statecode") };
                    qe.Criteria.AddCondition(idField, ConditionOperator.In, chunk);

                    foreach (var row in RetrieveAll(qe))
                    {
                        var entry = entries.First(x => x.Id == row.Id);
                        int state = row.GetAttributeValue<OptionSetValue>("statecode").Value;
                        found.Add(new ComponentInfo
                        {
                            Id = row.Id,
                            Name = row.GetAttributeValue<string>("name") ?? entry.Name,
                            Type = entry.Type,
                            Solution = entry.Solution,
                            IsOn = isStep ? state == 0 : state == 1
                        });
                    }
                }
            }
            return found;
        }

        private void ContinueRestore(SnapshotFile snap, List<ComponentInfo> current, string env, string fileName)
        {
            var todo = current.Where(c => !c.IsOn).ToList();
            int alreadyOn = current.Count - todo.Count;
            var missingEntries = snap.Items.GroupBy(x => x.Id).Select(g => g.First())
                                     .Where(x => !current.Any(c => c.Id == x.Id)).ToList();

            string summary = todo.Count + " to turn on, " + alreadyOn + " already on, " + missingEntries.Count + " not found";
            Log("Snapshot " + System.IO.Path.GetFileName(fileName) + " (taken " +
                snap.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + "): " + summary, Color.DarkBlue);

            foreach (var m in missingEntries)
                Log("      not found in this environment: " + m.Type + "  |  " + m.Name, Color.DarkOrange);

            if (todo.Count == 0)
            {
                MessageBox.Show("Nothing to restore.\n\n" + summary, "Restore snapshot",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // ----- dry run -----
            if (tsbDryRun.Checked)
            {
                Log("[dry run] Would turn ON " + todo.Count + " component(s) in " + env + ":", Color.DarkOrange);
                foreach (var c in todo)
                    Log("      " + c.Type + "  |  " + c.Name, Color.DarkOrange);

                MessageBox.Show("DRY RUN - nothing was changed.\n\n" + summary +
                    "\n\nUntick 'Dry run' in the toolbar to restore for real.",
                    "Dry run", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // ----- confirmation + protected-environment guard -----
            var answer = MessageBox.Show("Restore " + todo.Count + " component(s) in:\n\n" + env + "\n\n" + summary,
                "Confirm restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
            if (!ConfirmProtected(env, "Restore", todo.Count)) return;

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Restoring " + todo.Count + " component(s)...",
                Work = (worker, args) =>
                {
                    args.Result = ToggleComponents(todo, true, worker);
                },
                ProgressChanged = a =>
                {
                    SetWorkingMessage(Convert.ToString(a.UserState));
                },
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        Log("Restore FAILED: " + args.Error.Message, Color.Firebrick);
                        MessageBox.Show(args.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    int failed = ReportResults("Restore", true, (List<ToggleResult>)args.Result);
                    if (loadedComponents.Count > 0) RebindGrid();

                    if (failed > 0)
                    {
                        MessageBox.Show(failed + " component(s) failed. See the log for the reason of each one.",
                            "Restore finished with errors", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            });
        }

        /// <summary>Writes one log line per result, keeps the cached list in sync, returns the number of failures.</summary>
        private int ReportResults(string action, bool enable, List<ToggleResult> results)
        {
            int ok = 0, failed = 0;
            foreach (var r in results)
            {
                if (r.Success)
                {
                    ok++;
                    r.Item.IsOn = enable;
                    var cached = loadedComponents.FirstOrDefault(x => x.Id == r.Item.Id);
                    if (cached != null) cached.IsOn = enable;
                    Log("OK      " + r.Item.Type + "  |  " + r.Item.Name, Color.DarkGreen);
                }
                else
                {
                    failed++;
                    Log("FAILED  " + r.Item.Type + "  |  " + r.Item.Name + "  |  " + r.Error, Color.Firebrick);
                }
            }
            Log(action + " finished: " + ok + " succeeded, " + failed + " failed.",
                failed == 0 ? Color.DarkGreen : Color.Firebrick);
            return failed;
        }

        // =====================================================================
        //  PROTECTED ENVIRONMENTS: typing the environment name is required before any real change
        // =====================================================================
        private readonly List<string> protectedEnvs = new List<string>();

        private static string ProtectedFilePath()
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SolutionComponentToggler", "protected_environments.json");
        }

        private void LoadProtected()
        {
            try
            {
                string path = ProtectedFilePath();
                if (!System.IO.File.Exists(path)) return;
                var list = Newtonsoft.Json.JsonConvert.DeserializeObject<List<string>>(System.IO.File.ReadAllText(path));
                protectedEnvs.Clear();
                if (list != null) protectedEnvs.AddRange(list);
            }
            catch { /* a broken file just means "no protected environments" */ }
        }

        private void SaveProtected()
        {
            try
            {
                string path = ProtectedFilePath();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path,
                    Newtonsoft.Json.JsonConvert.SerializeObject(protectedEnvs, Newtonsoft.Json.Formatting.Indented));
            }
            catch (Exception ex)
            {
                Log("Could not save the protected-environment list: " + ex.Message, Color.Firebrick);
            }
        }

        private bool IsProtectedEnv(string env)
        {
            return !string.IsNullOrEmpty(env) &&
                   protectedEnvs.Any(x => string.Equals(x, env, StringComparison.OrdinalIgnoreCase));
        }

        private void ToggleProtect()
        {
            string env = ConnectionDetail?.OrganizationFriendlyName;
            if (string.IsNullOrEmpty(env))
            {
                tsbProtect.Checked = false;
                MessageBox.Show("Connect to an environment first.", "Protect env", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            protectedEnvs.RemoveAll(x => string.Equals(x, env, StringComparison.OrdinalIgnoreCase));
            if (tsbProtect.Checked) protectedEnvs.Add(env);
            SaveProtected();

            Log(tsbProtect.Checked
                ? env + " is now PROTECTED: you must type its name before any real change."
                : env + " is no longer protected.", Color.DarkBlue);
        }

        /// <summary>For protected environments, asks the user to type the environment name. Returns true to continue.</summary>
        private bool ConfirmProtected(string env, string action, int count)
        {
            if (!IsProtectedEnv(env)) return true;

            using (var f = new Form())
            {
                f.Text = "Protected environment";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.ClientSize = new Size(430, 150);

                var lbl = new Label
                {
                    Left = 12,
                    Top = 12,
                    Width = 406,
                    Height = 52,
                    Text = "'" + env + "' is marked as PROTECTED.\n" +
                           action + " " + count + " component(s)? Type the environment name exactly to continue:"
                };
                var txt = new TextBox { Left = 12, Top = 72, Width = 406 };
                var ok = new Button { Text = "Continue", Left = 246, Top = 108, Width = 80, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 338, Top = 108, Width = 80, DialogResult = DialogResult.Cancel };

                f.Controls.Add(lbl);
                f.Controls.Add(txt);
                f.Controls.Add(ok);
                f.Controls.Add(cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;

                if (f.ShowDialog(this) != DialogResult.OK) return false;

                if (!string.Equals(txt.Text.Trim(), env, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("The name did not match. Nothing was changed.", "Protected environment",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                return true;
            }
        }

        // =====================================================================
        //  HELPERS YOU WILL REUSE IN THE NEXT STEPS
        // =====================================================================

        /// <summary>Solution ids ticked in the left list.</summary>
        private List<Guid> GetCheckedSolutionIds()
        {
            return allSolutions.Where(x => x.Checked).Select(x => x.Id).ToList();
        }

        /// <summary>Component ids ticked (and visible) in the grid.</summary>
        private List<Guid> GetSelectedRowIds()
        {
            var ids = new List<Guid>();
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (!r.Visible) continue;
                bool ticked = Convert.ToBoolean(r.Cells[colSelect.Index].Value ?? false);
                Guid id;
                if (ticked && Guid.TryParse(Convert.ToString(r.Cells[colId.Index].Value), out id))
                    ids.Add(id);
            }
            return ids;
        }

        private void AddGridRow(string solution, string type, string name, string status, Guid id)
        {
            grid.Rows.Add(false, solution, type, name, status, id.ToString());
        }

        /// <summary>Writes a timestamped line to the log window (call from the UI thread only).</summary>
        private void Log(string message, Color? color = null)
        {
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.SelectionColor = color ?? Color.Black;
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
            txtLog.SelectionColor = Color.Black;
            txtLog.ScrollToCaret();
        }

        private void SetStatus(string text)
        {
            lblStatus.Text = text;
        }

        // =====================================================================
        //  LIST / GRID BEHAVIOUR
        // =====================================================================
        private void RefreshSolutionList()
        {
            string q = (txtSolutionSearch.Text ?? "").Trim();

            suppressItemCheck = true;
            clbSolutions.BeginUpdate();
            clbSolutions.Items.Clear();
            foreach (var s in allSolutions.Where(x => q.Length == 0 ||
                     x.ToString().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                clbSolutions.Items.Add(s, s.Checked);
            }
            clbSolutions.EndUpdate();
            suppressItemCheck = false;

            UpdateSolutionCount();
        }

        private void SetVisibleSolutionsChecked(bool value)
        {
            suppressItemCheck = true;
            for (int i = 0; i < clbSolutions.Items.Count; i++)
            {
                var item = (SolutionListItem)clbSolutions.Items[i];
                item.Checked = value;
                clbSolutions.SetItemChecked(i, value);
            }
            suppressItemCheck = false;
            UpdateSolutionCount();
        }

        private void UpdateSolutionCount()
        {
            lblSolutionCount.Text = allSolutions.Count(x => x.Checked) + " of " + allSolutions.Count + " selected";
        }

        private void ApplyGridSearch()
        {
            string q = (txtGridSearch.Text ?? "").Trim();

            grid.EndEdit();
            grid.CurrentCell = null;   // a hidden row cannot hold the current cell

            foreach (DataGridViewRow r in grid.Rows)
            {
                bool match = q.Length == 0 ||
                    Convert.ToString(r.Cells[colName.Index].Value).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    Convert.ToString(r.Cells[colSolution.Index].Value).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    Convert.ToString(r.Cells[colType.Index].Value).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                r.Visible = match;
            }
            UpdateCounts();
        }

        private void SetVisibleRowsSelected(bool value)
        {
            grid.EndEdit();
            foreach (DataGridViewRow r in grid.Rows)
                if (r.Visible) r.Cells[colSelect.Index].Value = value;
            UpdateCounts();
        }

        private void UpdateCounts()
        {
            int total = grid.Rows.Count;
            int visible = grid.Rows.Cast<DataGridViewRow>().Count(r => r.Visible);
            int selected = grid.Rows.Cast<DataGridViewRow>()
                .Count(r => r.Visible && Convert.ToBoolean(r.Cells[colSelect.Index].Value ?? false));

            lblGridCount.Text = "Showing " + visible + " of " + total + "   |   Selected: " + selected;
        }

        // =====================================================================
        //  CONNECTION CHANGE: never keep data from another environment
        // =====================================================================
        public override void UpdateConnection(IOrganizationService newService,
            ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);

            allSolutions.Clear();
            loadedComponents.Clear();
            RefreshSolutionList();
            grid.Rows.Clear();
            UpdateCounts();

            SetStatus("Connected to " + detail?.OrganizationFriendlyName);
            tsbProtect.Checked = IsProtectedEnv(detail?.OrganizationFriendlyName);
            Log("Connection changed to " + detail?.OrganizationFriendlyName + ". Lists cleared.", Color.DarkBlue);
        }
    }
}
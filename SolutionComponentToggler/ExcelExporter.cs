using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;

namespace SolutionComponentToggler
{
    /// <summary>One row for the Excel file.</summary>
    public class ExportItem
    {
        public string Solution;
        public string Type;      // CloudFlow | ClassicWorkflow | PluginStep
        public string Name;
        public string Status;    // Enabled | Disabled
        public string Id;
        public bool IsOn;
    }

    public static class ExcelExporter
    {
        private static readonly string[] TypeOrder = { "CloudFlow", "ClassicWorkflow", "PluginStep" };

        /// <summary>
        /// Creates the workbook: Summary, All Components, and one sheet per component type that has rows.
        /// </summary>
        public static void Write(string path, string environment, string filterText, List<ExportItem> items)
        {
            using (var wb = new XLWorkbook())
            {
                // ---------- Summary ----------
                var sum = wb.Worksheets.Add("Summary");
                sum.Cell(1, 1).Value = "Environment";
                sum.Cell(1, 2).Value = environment;
                sum.Cell(2, 1).Value = "Exported (UTC)";
                sum.Cell(2, 2).Value = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");
                sum.Cell(3, 1).Value = "Filter";
                sum.Cell(3, 2).Value = filterText;
                sum.Cell(4, 1).Value = "Total items";
                sum.Cell(4, 2).Value = items.Count;
                sum.Range(1, 1, 4, 1).Style.Font.Bold = true;

                sum.Cell(6, 1).Value = "Type";
                sum.Cell(6, 2).Value = "Enabled";
                sum.Cell(6, 3).Value = "Disabled";
                sum.Cell(6, 4).Value = "Total";
                var head = sum.Range(6, 1, 6, 4);
                head.Style.Font.Bold = true;
                head.Style.Fill.BackgroundColor = XLColor.LightGray;

                int r = 7;
                foreach (var t in TypeOrder)
                {
                    var ofType = items.Where(x => x.Type == t).ToList();
                    sum.Cell(r, 1).Value = t;
                    sum.Cell(r, 2).Value = ofType.Count(x => x.IsOn);
                    sum.Cell(r, 3).Value = ofType.Count(x => !x.IsOn);
                    sum.Cell(r, 4).Value = ofType.Count;
                    r++;
                }
                sum.Columns().AdjustToContents();

                // ---------- All components ----------
                WriteSheet(wb.Worksheets.Add("All Components"), items);

                // ---------- One sheet per type (only when it has rows) ----------
                foreach (var t in TypeOrder)
                {
                    var ofType = items.Where(x => x.Type == t).ToList();
                    if (ofType.Count > 0)
                        WriteSheet(wb.Worksheets.Add(SheetName(t)), ofType);
                }

                wb.SaveAs(path);
            }
        }

        private static string SheetName(string type)
        {
            switch (type)
            {
                case "CloudFlow": return "Cloud Flows";
                case "ClassicWorkflow": return "Classic Workflows";
                default: return "Plugin Steps";
            }
        }

        private static void WriteSheet(IXLWorksheet ws, List<ExportItem> items)
        {
            string[] headers = { "Solution", "Type", "Name", "Status", "Component Id" };
            for (int c = 0; c < headers.Length; c++)
                ws.Cell(1, c + 1).Value = headers[c];

            var head = ws.Range(1, 1, 1, headers.Length);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.LightGray;

            int row = 2;
            foreach (var i in items.OrderBy(x => x.Solution).ThenBy(x => x.Type).ThenBy(x => x.Name))
            {
                ws.Cell(row, 1).Value = i.Solution;
                ws.Cell(row, 2).Value = i.Type;
                ws.Cell(row, 3).Value = i.Name;
                ws.Cell(row, 4).Value = i.Status;
                ws.Cell(row, 5).Value = i.Id;

                ws.Cell(row, 4).Style.Fill.BackgroundColor = i.IsOn ? XLColor.LightGreen : XLColor.LightSalmon;
                row++;
            }

            ws.SheetView.FreezeRows(1);
            if (items.Count > 0)
                ws.Range(1, 1, row - 1, headers.Length).SetAutoFilter();
            ws.Columns().AdjustToContents();
        }
    }
}
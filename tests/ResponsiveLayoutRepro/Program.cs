using System.Reflection;
using System.Windows.Forms;

ApplicationConfiguration.Initialize();
var mainType = Assembly.Load("RAMnap").GetType("Ramnap.UI.MainForm", true)!;
using var form = (Form)Activator.CreateInstance(mainType, BindingFlags.Instance | BindingFlags.Public, null, [false, null], null)!;
var setView = mainType.GetMethod("SetView", BindingFlags.Instance | BindingFlags.NonPublic)!;
Control Field(string name) => (Control)mainType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
int failures = 0;
void Check(bool ok, string message)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {message}");
    if (!ok) failures++;
}

form.Shown += (_, _) =>
{
    foreach (var size in new[] { new Size(980, 640), new Size(1180, 780), new Size(1600, 900) })
    {
        form.ClientSize = size;
        Application.DoEvents();
        foreach (string page in new[] { "Dashboard", "Proses", "Riwayat", "Pengaturan" })
        {
            setView.Invoke(form, [page]);
            Application.DoEvents();
            CheckTabs(size, page);
            if (page == "Dashboard")
            {
                var list = Field("_list");
                Check(list is ListView lv && lv.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= lv.ClientSize.Width,
                    $"{size.Width}x{size.Height} dashboard columns fit");
                var root = (TableLayoutPanel)Field("_viewDash").Controls[0];
                var bar = (Panel)root.GetControlFromPosition(0, 1)!;
                var left = bar.Controls.OfType<FlowLayoutPanel>().Single(c => c.Dock == DockStyle.Left);
                var right = bar.Controls.OfType<FlowLayoutPanel>().Single(c => c.Dock == DockStyle.Right);
                Check(left.Right <= right.Left, $"{size.Width}x{size.Height} dashboard actions do not overlap");
                var children = Field("_childList");
                Check(children.Controls.Cast<Control>().All(c => c.Right <= children.ClientSize.Width),
                    $"{size.Width}x{size.Height} inspector child rows fit");
            }
            if (page == "Proses")
            {
                var list = (ListView)Field("_listProc");
                Check(list.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= list.ClientSize.Width,
                    $"{size.Width}x{size.Height} process columns fit");
            }
            if (page == "Riwayat")
            {
                var list = (ListView)Field("_listHist");
                Check(list.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= list.ClientSize.Width,
                    $"{size.Width}x{size.Height} history columns fit");
            }
        }
    }
    mainType.GetField("_exitRequested", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
    form.Close();
};

void CheckTabs(Size size, string page)
{
    var tabsPanel = Field("_tabsPanel");
    var tabs = (System.Collections.IDictionary)mainType.GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
    var controls = tabs.Values.Cast<Control>().ToArray();
    Check(controls.All(c => c.Left >= 0 && c.Right <= tabsPanel.ClientSize.Width), $"{size.Width}x{size.Height} {page} tabs stay in titlebar");
    Check(controls.Zip(controls.Skip(1)).All(pair => pair.First.Right <= pair.Second.Left), $"{size.Width}x{size.Height} {page} tabs do not overlap");
}

Application.Run(form);
if (failures > 0) Environment.ExitCode = 1;

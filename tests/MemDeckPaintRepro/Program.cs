using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
ApplicationConfiguration.Initialize();
var assembly = Assembly.Load("RAMnap");
var theme = assembly.GetType("Ramnap.UI.Theme", throwOnError: true)!;
theme.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, ["dark", "amber"]);
using var bitmap = new Bitmap(1180, 218);
using var graphics = Graphics.FromImage(bitmap);
using var paintArgs = new PaintEventArgs(graphics, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
var historyType = assembly.GetType("Ramnap.UI.HistChartPanel", throwOnError: true)!;
using var history = (Control)Activator.CreateInstance(historyType, nonPublic: true)!;
history.Size = new Size(400, 120);
historyType.GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(history, [paintArgs]);
var panelType = assembly.GetType("Ramnap.UI.Controls.MemDeckPanel", throwOnError: true)!;
using var panel = (Control)Activator.CreateInstance(panelType, nonPublic: true)!;
panel.Size = bitmap.Size;
try { panelType.GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(panel, [paintArgs]); }
catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
Console.WriteLine("MemDeckPanel.DrawToBitmap passed.");


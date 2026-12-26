using System;
using System.IO;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            ServerLog.Init(baseDir);
            string configPath = Path.Combine(baseDir, "server.ini");
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--config", StringComparison.OrdinalIgnoreCase))
                {
                    configPath = args[i + 1];
                }
            }

            ServerConfig config;
            ServerEngine engine;
            try
            {
                config = ServerConfig.Load(baseDir, configPath);
                engine = new ServerEngine(config);
            }
            catch (Exception ex)
            {
                ServerLog.Write("Fatal startup error: " + ex);
                MessageBox.Show(
                    "تعذر تشغيل الخادم:\n" + ex.Message + "\n\nتحقق من الملف server.ini ومن ملف الشهادة server.pfx ثم أعد التشغيل.",
                    "مدير الملفات البعيد",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1,
                    MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return 1;
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                ServerLog.Write("Unhandled UI exception: " + e.Exception);
                MessageBox.Show(
                    "حدث خطأ غير متوقع:\n" + e.Exception.Message + "\n\nتم تسجيل التفاصيل في server.log.",
                    "مدير الملفات البعيد",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1,
                    MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            };

            try
            {
                using (engine)
                {
                    Application.Run(new ServerForm(engine));
                }
            }
            catch (Exception ex)
            {
                ServerLog.Write("Fatal UI error: " + ex);
                MessageBox.Show(
                    "تعذر بدء الواجهة:\n" + ex.Message + "\n\nتم تسجيل التفاصيل في server.log.",
                    "مدير الملفات البعيد",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1,
                    MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return 1;
            }
            return 0;
        }
    }
}

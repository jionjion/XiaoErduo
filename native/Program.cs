using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly:AssemblyTitle("小耳朵")]
[assembly:AssemblyProduct("XiaoErduo")]
[assembly:AssemblyDescription("Windows 原生桌宠")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace XiaoErduo
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            if (args.Length == 2 && (args[0] == "--self-test" || args[0] == "--measure" || args[0] == "--smoke"))
                return Check(args[0], Path.GetFullPath(args[1]));
            if (args.Length != 0) return 2;
            try
            {
                bool first;
                using (var opened = new EventWaitHandle(false, EventResetMode.AutoReset,
                                                        @"Local\XiaoErduo.Native.Show", out first))
                {
                    if (!first)
                    {
                        opened.Set();
                        return 0;
                    }
                    var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                            "XiaoErduo");
                    using (var instance = new PetApplication(root, false)) using (var wake =
                                                                                      new Timer { Interval = 600 })
                    {
                        wake.Tick += (s, e) =>
                        {
                            if (opened.WaitOne(0)) instance.Reveal();
                        };
                        wake.Start();
                        Application.Run(instance);
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法继续运行小耳朵，请检查本地文件与 Windows 运行环境。\n" + ex.GetType().Name,
                                "小耳朵", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }
        private static int Check(string mode, string output)
        {
            if (Directory.Exists(output) || File.Exists(output)) return 2;
            Directory.CreateDirectory(output);
            string log = Path.Combine(output, "run.log");
            void Log(string message) => File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + "  " +
                                                                    message + Environment.NewLine);
            string Dir(string key) => Directory.CreateDirectory(Path.Combine(output, key)).FullName;
            try
            {
                Log(mode + "  " + Process.GetCurrentProcess().Id);
                if (mode == "--self-test")
                {
                    ServicesTests.Run(Dir("services"));
                    Log("services OK");
                    ModelTests.Run(Dir("model"));
                    Log("offline model OK");
                    RenderTests.Run(Dir("render"));
                    Log("119 actions / 595 samples OK");
                    BehaviorTests.Run();
                    Log("behavior, window and DPI messages OK");
                    ToolsWindow.SelfTest(Dir("tools"));
                    Log("tools OK");
                }
                else
                {
                    using (var app = new PetApplication(Dir("profile"), true))
                    {
                        app.BeginCheck(mode, output, Log);
                        Application.Run(app);
                        if (!app.Checked)
                            throw new InvalidOperationException("Application closed before completion.");
                    }
                }
                Log("PASS");
                return 0;
            }
            catch (Exception ex)
            {
                Log(ex.ToString());
                return 1;
            }
        }
    }
}

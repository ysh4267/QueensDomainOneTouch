using System;
using System.Linq;
using System.Windows.Forms;

namespace QueensDomainOneTouch
{
    static class Program
    {
        /// <summary>인자는 관리자 권한으로 다시 실행할 때 앞서 고른 내용을 넘기는 데 쓴다.</summary>
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var at = Array.IndexOf(args, "--path");
            var path = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
            Application.Run(new MainForm(path,
                !args.Contains("--no-korean"), !args.Contains("--no-coop"), !args.Contains("--no-share"), args.Contains("--start")));
        }
    }
}

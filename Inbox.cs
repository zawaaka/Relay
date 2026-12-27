using System;
using System.IO;

namespace VibeBridge
{
    public static class Inbox
    {
        // Переносит обработанный файл из Downloads в .vibebridge\inbox.
        public static void Move(string project, string source)
        {
            if (!File.Exists(source)) return;
            string dir = Path.Combine(ContextPacker.DataDir(project), "inbox");
            Directory.CreateDirectory(dir);
            string name = Path.GetFileName(source);
            string target = Path.Combine(dir, name);
            int number = 1;
            while (File.Exists(target))
            {
                target = Path.Combine(dir, string.Format("{0}_{1}_{2}",
                    DateTime.Now.ToString("yyyyMMdd_HHmmss"), number, name));
                number++;
            }
            File.Move(source, target);
        }
    }
}

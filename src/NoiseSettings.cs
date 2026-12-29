using System;
using System.IO;
using System.Security;

namespace Lalo.Voiceprint
{
    internal static class NoiseSettings
    {
        public static readonly int[] Levels = { 0, 6, 12, 18, 21 };
        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaloVoiceprint");
        private static readonly string FilePath = Path.Combine(Folder, "noise-suppression.txt");

        public static string Label(int db) { return db == 0 ? "关闭" : db + " dB"; }

        public static int Load()
        {
            try
            {
                int value;
                if (File.Exists(FilePath) && int.TryParse(File.ReadAllText(FilePath), out value)
                    && Array.IndexOf(Levels, value) >= 0) return value;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            return 0;
        }

        public static bool Save(int db)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, db.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }
    }
}

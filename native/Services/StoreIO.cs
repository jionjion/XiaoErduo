using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace XiaoErduo
{
    internal static class StoreIO
    {
        public const string Conflict = "文件已被其他窗口或程序修改，请刷新后重试。";
        public const string Corrupt = "数据文件格式损坏或版本不支持，已保留原文件。";
        public const string Limit = "记录数量或文件大小已达上限，请先整理。";
        private const string Unsafe = "拒绝访问链接或非普通文件。";
        private const int MaxBytes = 512 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal static JavaScriptSerializer Json() => new JavaScriptSerializer { RecursionLimit = 24, MaxJsonLength = 1024 * 1024 };

        internal static void Require(bool valid, string message = Corrupt)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        internal static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }

        // JSON.stringify for a string or null. JavaScriptSerializer HTML escaping would
        // otherwise change SHA-256 revisions of Markdown containing HTML comments.
        internal static string Quote(string value)
        {
            if (value == null) return "null";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")
                .Replace("\r", "\\r").Replace("\t", "\\t").Replace("\b", "\\b").Replace("\f", "\\f") + "\"";
        }

        internal static Dictionary<string, object> Fields(object value, string required, string optional = "")
        {
            var obj = value as Dictionary<string, object>;
            var keys = required.Split(' ');
            Require(obj != null && keys.All(obj.ContainsKey) && !obj.Keys.Except(keys).Except(
                optional.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Any());
            return obj;
        }

        internal static void Types(Dictionary<string, object> obj, string strings = "", string numbers = "", string flags = "")
        {
            if (strings.Length > 0) foreach (string key in strings.Split(' ')) Require(obj[key] is string);
            if (numbers.Length > 0) foreach (string key in numbers.Split(' ')) Require(obj[key] is int || obj[key] is long);
            if (flags.Length > 0) foreach (string key in flags.Split(' ')) Require(obj[key] is bool);
        }

        internal static object[] List(object obj, int limit)
        {
            var items = obj as object[];
            Require(items != null && items.Length <= limit);
            return items;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInfoData
        {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME creation, access, write;
            public uint serial, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfoData info);

        internal static void EnsureDirectory(string path)
        {
            var directory = new DirectoryInfo(path);
            for (var dir = directory; dir != null; dir = dir.Parent)
            {
                if (dir.Exists) Require((dir.Attributes & FileAttributes.ReparsePoint) == 0, Unsafe);
            }
            Directory.CreateDirectory(path);
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, Unsafe);
        }

        internal static string Read(string path, int maximum = MaxBytes)
        {
            try
            {
                Require((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0, Unsafe);
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    FileInfoData info;
                    Require(GetFileInformationByHandle(file.SafeFileHandle, out info) && info.links == 1, Unsafe);
                    Require(file.Length <= maximum, Limit);
                    byte[] bytes = new byte[(int)file.Length];
                    int count = 0;
                    while (count < bytes.Length)
                    {
                        int read = file.Read(bytes, count, bytes.Length - count);
                        Require(read > 0, Conflict);
                        count += read;
                    }
                    return Utf8.GetString(bytes);
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (DecoderFallbackException) { throw new InvalidOperationException(Corrupt); }
        }

        internal static T Guard<T>(Func<T> operation)
        {
            try { return operation(); }
            catch (InvalidOperationException) { throw; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                throw new InvalidOperationException("无法读写本地文件，请检查目录权限和剩余空间。", ex);
            }
        }

        internal static T Locked<T>(string directory, string name, Func<T> operation)
        {
            return Guard(() => {
                EnsureDirectory(directory);
                string lockPath = Path.Combine(directory, "." + name + ".lock");
                FileStream lease;
                try
                {
                    lease = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                }
                catch (IOException)
                {
                    throw new InvalidOperationException("文件正在使用中，请稍后重试。如有遗留锁，请先关闭全部实例再检查 ." + name + ".lock。");
                }
                using (lease) return operation();
            });
        }

        // Stage and flush in the same directory. Never fall back to deleting the old file.
        internal static void Write(string path, string value, string expected, Func<bool> othersUnchanged = null)
        {
            byte[] bytes = Utf8.GetBytes(value);
            Require(bytes.Length <= MaxBytes, Limit);
            string tmp = Path.Combine(Path.GetDirectoryName(path), "." + Guid.NewGuid().ToString("N") + ".tmp");
            bool staged = false;
            try
            {
                using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    staged = true;
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                Require((othersUnchanged == null || othersUnchanged()) && Read(path) == expected, Conflict);
                if (expected == null) File.Move(tmp, path);
                else File.Replace(tmp, path, null);
                staged = false;
            }
            finally
            {
                if (staged) File.Delete(tmp);
            }
        }
    }
}

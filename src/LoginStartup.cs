using System;
using System.IO;
using Microsoft.Win32;

namespace NextThing
{
    internal enum LoginRegistration { Off, On, OtherLocation }

    internal sealed class LoginStartup
    {
        internal const string LogonArgument = "--startup";
        internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string ValueName = "NextThing.Desktop";
        private readonly RegistryKey root;
        private readonly string subkey, command;

        internal LoginStartup(RegistryKey root, string subkey, string executable)
        {
            this.root = root;
            this.subkey = subkey;
            command = "\"" + Path.GetFullPath(executable) + "\" " + LogonArgument;
        }

        internal LoginRegistration Read()
        {
            using (RegistryKey key = root.OpenSubKey(subkey))
            {
                object value = key == null ? null : key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null) return LoginRegistration.Off;
                return String.Equals(value as string, command, StringComparison.OrdinalIgnoreCase)
                    ? LoginRegistration.On : LoginRegistration.OtherLocation;
            }
        }

        internal void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                if (command.Length > 260) throw new PathTooLongException("请把程序移至较短的路径，再勾选开机自启动。");
                using (RegistryKey key = root.CreateSubKey(subkey))
                    key.SetValue(ValueName, command, RegistryValueKind.String);
            }
            else
            {
                using (RegistryKey key = root.OpenSubKey(subkey, true))
                    if (key != null) key.DeleteValue(ValueName, false);
            }
        }
    }
}

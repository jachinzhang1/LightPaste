using System;
using System.Collections;
using System.Reflection;
using System.Security.Principal;

namespace LightPaste
{
    // Only handles Windows-created inbound prompts for this exact executable.
    // No elevated process is started during discovery, startup or transfer.
    internal static class Firewall
    {
        internal static string Program
        {
            get
            {
                return Assembly.GetExecutingAssembly().Location;
            }
        }

        static IEnumerable Rules()
        {
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            return (IEnumerable)policy.Rules;
        }

        static bool Blocked(dynamic rule)
        {
            return rule.Enabled && rule.Direction == 1 && rule.Action == 0 &&
                string.Equals((string)rule.ApplicationName, Program, StringComparison.OrdinalIgnoreCase) &&
                (rule.Protocol == 6 || rule.Protocol == 17);
        }

        public static bool Check()
        {
            try
            {
                foreach (dynamic rule in Rules())
                    if (Blocked(rule))
                        return true;
            }
            catch
            {
            }

            return false;
        }

        public static int Configure()
        {
            try
            {
                if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    return 1;
                int count = 0;
                foreach (dynamic rule in Rules())
                {
                    if (!Blocked(rule))
                        continue;
                    if (!string.Equals((string)rule.Name, System.IO.Path.GetFileName(Program), StringComparison.OrdinalIgnoreCase) ||
                        !string.IsNullOrEmpty((string)rule.Grouping) ||
                        (rule.Profiles & ~6) != 0 ||
                        rule.RemoteAddresses != "*" ||
                        rule.RemotePorts != "*" ||
                        (rule.LocalPorts != "*" && rule.LocalPorts != Transport.Port.ToString()))
                        continue;
                    // Narrow the scope before changing the action. Never touch other apps.
                    rule.LocalPorts = Transport.Port.ToString();
                    rule.RemoteAddresses = "LocalSubnet,100.64.0.0/255.192.0.0";
                    rule.Action = 1;
                    count++;
                }

                return count > 0 && !Check() ? 0 : 2;
            }
            catch
            {
                return 3;
            }
        }
    }
}

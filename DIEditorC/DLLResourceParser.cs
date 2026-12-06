using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace DIEditorC
{
    public class DLLResourceParser
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHLoadIndirectString(
        string pszSource,
        StringBuilder pszOutBuf,
        int cchOutBuf,
        IntPtr ppvReserved);

        public static string ParseResource(string resourceString)
        {
            StringBuilder sb = new StringBuilder(1024);
            int result = SHLoadIndirectString(resourceString, sb, sb.Capacity, IntPtr.Zero);
            if (result == 0)
            {
                return sb.ToString();
            }
            else
            {
                throw new Exception($"Failed to parse resource string: {resourceString}. Error code: {result}");
            }
        }
    }
}

using System;
using System.IO;
using System.Windows.Forms;
#if UNRELATED
[assembly:System.Reflection.AssemblyProduct("Other")]
#else
[assembly:System.Reflection.AssemblyProduct("TORB")]
#endif
internal static class InstallerWindow
{
    [STAThread] private static void Main(string[] args)
    {
        using(var form=new Form { Text="Synthetic installer fixture", Width=360, Height=160 })
        {
            form.FormClosed += delegate { if(args.Length==1) File.WriteAllText(args[0],"closed normally"); };
            Application.Run(form);
        }
    }
}

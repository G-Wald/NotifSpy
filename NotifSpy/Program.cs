using System;
using System.Windows.Forms;

namespace NotifSpy
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();

            // Capturer le contexte UI avant de lancer l'app
            SynchronizationContext.SetSynchronizationContext(
                new WindowsFormsSynchronizationContext());

            Application.Run(new TrayApp());
        }
    }
}

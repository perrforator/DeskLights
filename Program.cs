namespace DeskLights
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            var startInTray = args.Any(argument => argument.Equals("--startup", StringComparison.OrdinalIgnoreCase));
            Application.Run(new Form1(startInTray));
        }
    }
}

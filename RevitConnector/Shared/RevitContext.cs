using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevitConnector.Shared
{
    public static class RevitContext
    {
        public static UIApplication UiApp { get; set; }

        public static Document Document { get; set; }

        static RevitContext()
        {
            RevitConnector.Logging.ConnectorLogger.Info("RevitContext initialized");
        }
    }
}
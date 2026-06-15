using System;
using System.Reflection;
using Autodesk.Revit.UI;
using RevitConnector.Logging;

namespace RevitConnector.Application
{
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            string tabName = "Data Exchange Connector";

            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
            }

            ConnectorLogger.Info("-------------------------------------------------------RevitConnector App OnStartup invoked-------------------------------------------------------");

            RibbonPanel panel =
                application.CreateRibbonPanel(tabName, "Connector");

            string assemblyPath =
                Assembly.GetExecutingAssembly().Location;

            PushButtonData buttonData =
                new PushButtonData(
                    "OpenConnector",
                    "Data Exchange",
                    assemblyPath,
                    "RevitConnector.Commands.OpenConnectorCommand");

            panel.AddItem(buttonData);

            ConnectorLogger.Info("RevitConnector UI initialized and ribbon button added");
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            ConnectorLogger.Info("-------------------------------------------------------RevitConnector App OnShutdown invoked-------------------------------------------------------");
            return Result.Succeeded;
        }
    }
}
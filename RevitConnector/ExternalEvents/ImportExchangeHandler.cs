using Autodesk.Revit.UI;
using RevitConnector.Logging;
using RevitConnector.Services;

public class ImportExchangeHandler : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        ConnectorLogger.Info(
        $"ExternalEvent Execute - UIDoc Null = {app?.ActiveUIDocument == null}");

        ConnectorLogger.Info(
            $"ExternalEvent Execute - Doc = {app?.ActiveUIDocument?.Document?.Title}");

        ExchangeImporter.ImportExchange(
            app.ActiveUIDocument?.Document);
    }

    public string GetName()
    {
        return "Import Exchange";
    }
}
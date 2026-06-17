using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitConnector.ExternalEvents;
using RevitConnector.Logging;
using RevitConnector.Services;
using RevitConnector.Shared;
using SharedModels;

namespace RevitConnector.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenConnectorCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            ConnectorLogger.Info("OpenConnectorCommand Execute invoked");
            RevitContext.UiApp = commandData.Application;

            RevitContext.Document =
                commandData.Application
                    .ActiveUIDocument
                    .Document;

            ConnectorLogger.Info(
    $"Document Name = {RevitContext.Document?.Title}");

            ExchangeContext.ImportExchangeAction = () =>
            {
                RevitExternalEvents
                    .ImportExchangeEvent
                    ?.Raise();
            };

            ExchangeBuilder.Build();

                var window = new SampleConnector.SampleHostWindow();

            ConnectorLogger.Info("Connector window opened");

            return Result.Succeeded;
        }
    }
}
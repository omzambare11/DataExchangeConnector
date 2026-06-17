using Autodesk.Revit.UI;
using RevitConnector.Logging;
using RevitConnector.Shared;
using SharedModels;
using System.Linq;
using System.Windows;

namespace RevitConnector.Services
{
    public static class ExchangeBuilder
    {
        public static void Build()
        {

            ConnectorLogger.Info(
        $"ExchangeBuilder.Build invoked");

            ConnectorLogger.Info(
                $"Document Null = {RevitContext.Document == null}");

            if (RevitContext.Document == null)
            {
                ConnectorLogger.Error(
                    "RevitContext.Document is NULL");
                return;
            }

            RevitConnector.Logging.ConnectorLogger.Info("ExchangeBuilder.Build invoked");
            ExchangeContext.Clear();

            var all = RevitElementReader.GetAllElements(RevitContext.Document);

            ExchangeContext.Elements = all
    .Where(e =>
        e.Category == "Walls" ||
        e.Category == "Doors" ||
        e.Category == "Windows" ||
        e.Category == "Floors" ||
        e.Category == "Ceilings" ||
        e.Category == "Roofs" ||
        e.Category == "Structural Columns")
    .ToList();

            var categories = string.Join("\n", all
    .Select(e => e.Category)
    .Distinct()
    .OrderBy(c => c));
            RevitConnector.Logging.ConnectorLogger.Info($"ExchangeBuilder built {ExchangeContext.Elements.Count} elements and {categories.Split('\n').Length} categories");
        }
    }
}
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitConnector.Logging;
using RevitConnector.Shared;
using SharedModels;
using System.Linq;
using System.Collections.Generic;

namespace RevitConnector.Services
{
    public static class ExchangeImporter
    {
        public static void ImportExchange(Document doc)
        {
            ConnectorLogger.Info(
        $"ImportExchange START - Doc Null = {doc == null}");

            if (doc == null)
            {
                ConnectorLogger.Error(
                    "ImportExchange received NULL document");
                return;
            }

            //var elements = ExchangeContext.Elements;

            //if (elements == null || !elements.Any())
            //    return;
            var elements = ExchangeContext.Elements;

            ConnectorLogger.Info(
                $"ImportExchange Elements Count = {elements?.Count ?? 0}");

            if (elements == null)
            {
                ConnectorLogger.Error(
                    "ExchangeContext.Elements is NULL");
                return;
            }

            if (!elements.Any())
            {
                ConnectorLogger.Error(
                    "ExchangeContext.Elements is EMPTY");
                return;
            }

            foreach (var e in elements)
            {
                ConnectorLogger.Info(
                    $"Element Id={e.Id} Name={e.Name} Category={e.Category}");

                ConnectorLogger.Info(
                    $"BBox: {e.MinX},{e.MinY},{e.MinZ} -> {e.MaxX},{e.MaxY},{e.MaxZ}");
            }


            ConnectorLogger.Info(
    "Starting Revit Transaction");
            using (Transaction tx =
                new Transaction(doc, "Import Exchange"))
            {
                tx.Start();

                foreach (var e in elements)
                {
                    XYZ center = new XYZ((e.MinX + e.MaxX) / 2.0, (e.MinY + e.MaxY) / 2.0, (e.MinZ + e.MaxZ) / 2.0);

                    DirectShape ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel));
                    ds.ApplicationId = "DXSDK";
                    ds.ApplicationDataId = e.Id;

                    double dx = e.MaxX - e.MinX;
                    double dy = e.MaxY - e.MinY;
                    double dz = e.MaxZ - e.MinZ;

                    double halfX = dx > 0 ? dx / 2.0 : 0.5;
                    double halfY = dy > 0 ? dy / 2.0 : 0.5;
                    double depth = dz > 0 ? dz : 1.0;

                    double z0 = center.Z - (depth / 2.0);

                    XYZ p1 = new XYZ(center.X - halfX, center.Y - halfY, z0);
                    XYZ p2 = new XYZ(center.X + halfX, center.Y - halfY, z0);
                    XYZ p3 = new XYZ(center.X + halfX, center.Y + halfY, z0);
                    XYZ p4 = new XYZ(center.X - halfX, center.Y + halfY, z0);

                    CurveLoop profile = new CurveLoop();
                    profile.Append(Line.CreateBound(p1, p2));
                    profile.Append(Line.CreateBound(p2, p3));
                    profile.Append(Line.CreateBound(p3, p4));
                    profile.Append(Line.CreateBound(p4, p1));

                    IList<CurveLoop> profiles = new List<CurveLoop> { profile };

                    Solid box = GeometryCreationUtilities.CreateExtrusionGeometry(profiles, XYZ.BasisZ, depth);
                    if (box != null)
                    {
                        ds.SetShape(new GeometryObject[] { box });
                    }
                    else
                    {
                        Point p = Point.Create(center);
                        ds.SetShape(new GeometryObject[] { p });
                    }

                    tx.Commit();
                    ConnectorLogger.Info(
        "Transaction Committed");
                }
            }
        }
    }
}
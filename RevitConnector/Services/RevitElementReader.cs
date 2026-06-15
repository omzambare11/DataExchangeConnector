using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using SharedModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Generic;

namespace RevitConnector.Services
{
    public static class RevitElementReader
    {
        // ── public entry point ────────────────────────────────────────────────
        public static List<ElementData> GetAllElements(Document doc)
        {
            RevitConnector.Logging.ConnectorLogger.Info("RevitElementReader.GetAllElements invoked");
            var results = new List<ElementData>();

            results.AddRange(CollectSolidElements<Wall>(doc, "Walls"));
            results.AddRange(CollectSolidElements<Floor>(doc, "Floors"));
            results.AddRange(CollectSolidElements<Ceiling>(doc, "Ceilings"));
            results.AddRange(CollectSolidElements<RoofBase>(doc, "Roofs"));
            results.AddRange(CollectFamilyInstances(doc));
            //results.AddRange(CollectModelCurves(doc));

            return results;
        }

        // ── solid-based elements (Wall, Floor, Ceiling, Roof) ─────────────────
        private static List<ElementData> CollectSolidElements<T>(
            Document doc, string category) where T : Element
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(T))
                .WhereElementIsNotElementType()
                .Cast<T>()
                .Select(e => BuildFromSolid(doc, e, category))
                .Where(e => e != null)
                .ToList();
        }

        // ── family instances: Doors, Windows, Columns, Furniture, etc. ────────
        private static List<ElementData> CollectFamilyInstances(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(FamilyInstance))
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .Select(fi => BuildFromSolid(doc, fi, fi.Category?.Name ?? "Generic"))
                .Where(e => e != null)
                .ToList();
        }

        // ── build ElementData from solid geometry ─────────────────────────────
        private static ElementData BuildFromSolid(Document doc, Element e, string category)
        {
            BoundingBoxXYZ bbox = e.get_BoundingBox(null);
            if (bbox == null) return null;

            var meshData = ExtractMesh(e);

            return new ElementData
            {
                Id = e.Id.ToString(),
                Name = e.Name,
                Category = category,
                FamilyType = doc.GetElement(e.GetTypeId())?.Name,
                Level = GetLevelName(doc, e),

                Length = e.LookupParameter("Length")?.AsDouble() ?? 0,
                Area = e.LookupParameter("Area")?.AsDouble() ?? 0,
                Volume = e.LookupParameter("Volume")?.AsDouble() ?? 0,

                Height =
                    e.LookupParameter("Unconnected Height")?.AsDouble()
                    ?? e.LookupParameter("Height")?.AsDouble()
                    ?? 0,

                Width =
                    e.LookupParameter("Width")?.AsDouble()
                    ?? 0,

                Sill =
                    e.LookupParameter("Sill Height")?.AsDouble()
                    ?? 0,

                MinX = bbox.Min.X,
                MinY = bbox.Min.Y,
                MinZ = bbox.Min.Z,

                MaxX = bbox.Max.X,
                MaxY = bbox.Max.Y,
                MaxZ = bbox.Max.Z,

                Parameters = ReadParameters(e),
                MaterialName = GetMaterialName(e, doc),

                Geometry = meshData,
                ColorR = GetElementColor(doc, e)[0],
                ColorG = GetElementColor(doc, e)[1],
                ColorB = GetElementColor(doc, e)[2],
               
            };


        }

        

        private static string GetLevelName(Document doc, Element e)
        {
            try
            {
                Parameter levelParam =
                    e.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM);

                if (levelParam != null)
                {
                    ElementId levelId = levelParam.AsElementId();

                    if (levelId != ElementId.InvalidElementId)
                    {
                        return doc.GetElement(levelId)?.Name ?? "";
                    }
                }

                Parameter refLevelParam =
                    e.get_Parameter(BuiltInParameter.SCHEDULE_LEVEL_PARAM);

                if (refLevelParam != null)
                {
                    ElementId levelId = refLevelParam.AsElementId();

                    if (levelId != ElementId.InvalidElementId)
                    {
                        return doc.GetElement(levelId)?.Name ?? "";
                    }
                }
            }
            catch
            {
            }

            return "";
        }


        private static int[] GetElementColor(Document doc, Element e)
        {
            try
            {
                // Try surface pattern material first (most visible)
                var materialIds = e.GetMaterialIds(false);
                if (materialIds != null && materialIds.Count > 0)
                {
                    // Get material with largest area
                    ElementId dominantId = null;
                    double maxArea = 0;

                    foreach (var matId in materialIds)
                    {
                        double area = e.GetMaterialArea(matId, false);
                        if (area > maxArea)
                        {
                            maxArea = area;
                            dominantId = matId;
                        }
                    }

                    if (dominantId != null)
                    {
                        var material = doc.GetElement(dominantId) as Material;
                        if (material != null &&
                            material.Color.IsValid &&
                            !(material.Color.Red == 0 &&
                              material.Color.Green == 0 &&
                              material.Color.Blue == 0))
                        {
                            return new[]
                            {
                        (int)material.Color.Red,
                        (int)material.Color.Green,
                        (int)material.Color.Blue
                    };
                        }
                    }
                }

                // Fallback: try element's own color override
                var overrideParam = e.get_Parameter(
                    BuiltInParameter.FAMILY_BASE_LEVEL_PARAM);

                // Fallback: category color
                if (e.Category != null && e.Category.LineColor.IsValid)
                {
                    return new[]
                    {
                (int)e.Category.LineColor.Red,
                (int)e.Category.LineColor.Green,
                (int)e.Category.LineColor.Blue
            };
                }
            }
            catch { }

            // Default grey
            return new[] { 200, 200, 200 };
        }

        // ── mesh extraction from solid faces ──────────────────────────────────
        private static MeshData ExtractMesh(Element e)
        {
            var meshData = new MeshData();
            var doc = e.Document;
            var options = new Options { DetailLevel = ViewDetailLevel.Fine };
            var geomElem = e.get_Geometry(options);

            if (geomElem == null) return meshData;

            foreach (GeometryObject obj in geomElem)
                ProcessGeometryObject(obj, meshData, doc, e);

            return meshData;
        }

        private static void ProcessGeometryObject(GeometryObject obj, MeshData meshData, Document doc, Element e)
        {
            if (obj is Solid solid && solid.Volume > 0)
            {
                ExtractFromSolid(solid, meshData, doc, e);
            }
            else if (obj is GeometryInstance gi)
            {
                // Use GetInstanceGeometry() for world coordinates
                var transform = gi.Transform;
                foreach (GeometryObject inner in gi.GetInstanceGeometry())
                    ProcessGeometryObject(inner, meshData, doc, e);
            }
        }

        private static void ExtractFromSolid(Solid solid, MeshData meshData, Document doc, Element e)
        {
            foreach (Face face in solid.Faces)
            {
                // Get face material color
                int[] faceColor = new[] { 200, 200, 200 };
                try
                {
                    var matId = face.MaterialElementId;
                    if (matId != null && matId != ElementId.InvalidElementId)
                    {
                        var mat = doc.GetElement(matId) as Material;
                        if (mat != null && mat.Color.IsValid)
                        {
                            faceColor = new[]
                            {
                        (int)mat.Color.Red,
                        (int)mat.Color.Green,
                        (int)mat.Color.Blue
                    };
                        }
                    }
                }
                catch { }

                var revitMesh = face.Triangulate();
                for (int i = 0; i < revitMesh.NumTriangles; i++)
                {
                    var tri = revitMesh.get_Triangle(i);
                    int startIndex = meshData.Vertices.Count;

                    for (int v = 0; v < 3; v++)
                    {
                        XYZ p = tri.get_Vertex(v);
                        meshData.Vertices.Add(new[] { p.X, p.Y, p.Z });
                    }

                    meshData.Faces.Add(new[] { startIndex, startIndex + 1, startIndex + 2 });
                    meshData.FaceColors.Add(faceColor);
                }
            }
        }

        

     

        private static Dictionary<string, string> ReadParameters(Element e)
        {
            var parameters = new Dictionary<string, string>();

            foreach (Parameter p in e.Parameters)
            {
                try
                {
                    if (p.Definition == null)
                        continue;

                    string name = p.Definition.Name;

                    string value = p.AsValueString();

                    if (string.IsNullOrWhiteSpace(value))
                        value = p.AsString();

                    if (string.IsNullOrWhiteSpace(value))
                        continue;

                    parameters[name] = value;
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.Message);
                }
            }

            return parameters;
        }

        private static string GetMaterialName(Element e, Document doc)
        {
            foreach (ElementId id in e.GetMaterialIds(false))
            {
                Material mat = doc.GetElement(id) as Material;

                if (mat != null)
                    return mat.Name;
            }

            return "";
        }
    }
}
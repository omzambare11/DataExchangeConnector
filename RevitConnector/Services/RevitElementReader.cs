using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using RevitConnector.Logging;
using SharedModels;
using System;
using System.Collections.Generic;
using System.Collections.Generic;
using System.Linq;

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
            ConnectorLogger.Info(
    $"Document Null = {doc == null}");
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
            ConnectorLogger.Info(
    $"Document Null = {doc == null}");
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

            // Start processing with identity/world transform
            var identity = Autodesk.Revit.DB.Transform.Identity;
            // global vertex map for this element to avoid duplicated vertices across solids
            var globalVertexMap = new Dictionary<string, int>();
            foreach (GeometryObject obj in geomElem)
                ProcessGeometryObject(obj, meshData, doc, e, identity, globalVertexMap);

            // Log basic mesh stats and sample transformed vertices + bounding box
            if (meshData.Vertices.Count == 0 || meshData.Faces.Count == 0)
            {
                ConnectorLogger.Warning($"ExtractMesh: element {e.Id} produced empty geometry -> Vertices={meshData.Vertices.Count} Faces={meshData.Faces.Count}");
            }
            else
            {
                double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
                double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

                foreach (var v in meshData.Vertices)
                {
                    if (v[0] < minX) minX = v[0];
                    if (v[1] < minY) minY = v[1];
                    if (v[2] < minZ) minZ = v[2];

                    if (v[0] > maxX) maxX = v[0];
                    if (v[1] > maxY) maxY = v[1];
                    if (v[2] > maxZ) maxZ = v[2];
                }

                var sampleCount = Math.Min(5, meshData.Vertices.Count);
                var samples = new List<string>();
                for (int i = 0; i < sampleCount; i++)
                {
                    var v = meshData.Vertices[i];
                    samples.Add($"[{Math.Round(v[0],6)},{Math.Round(v[1],6)},{Math.Round(v[2],6)}]");
                }

                ConnectorLogger.Info($"ExtractMesh: element {e.Id} -> Vertices={meshData.Vertices.Count} Faces={meshData.Faces.Count} BBoxMin=[{Math.Round(minX,6)},{Math.Round(minY,6)},{Math.Round(minZ,6)}] BBoxMax=[{Math.Round(maxX,6)},{Math.Round(maxY,6)},{Math.Round(maxZ,6)}] Samples={string.Join(";", samples)}");
            }

            return meshData;
        }



        private static void ProcessGeometryObject(
    GeometryObject obj,
    MeshData meshData,
    Document doc,
    Element e,
    Autodesk.Revit.DB.Transform transform,
    Dictionary<string, int> globalVertexMap)
        {
            if (obj is Solid solid)
            {
                if (solid.Volume > 0)
                {
                    ExtractFromSolid(
                        solid,
                        meshData,
                        doc,
                        e,
                        transform,
                        globalVertexMap);
                }
            }
            else if (obj is GeometryInstance gi)
            {
                ConnectorLogger.Info(
                    $"GeometryInstance Found Element={e.Id} " +
                    $"Origin={gi.Transform.Origin.X}," +
                    $"{gi.Transform.Origin.Y}," +
                    $"{gi.Transform.Origin.Z}");

                //
                // IMPORTANT:
                // GetInstanceGeometry() already returns geometry
                // in world coordinates.
                //
                foreach (GeometryObject inner in gi.GetInstanceGeometry())
                {
                    ProcessGeometryObject(
                        inner,
                        meshData,
                        doc,
                        e,
                        Autodesk.Revit.DB.Transform.Identity,
                        globalVertexMap);
                }
            }
        }
        //private static void ProcessGeometryObject(GeometryObject obj, MeshData meshData, Document doc, Element e, Autodesk.Revit.DB.Transform transform, Dictionary<string, int> globalVertexMap)
        //{
        //    if (obj is Solid solid && solid.Volume > 0)
        //    {
        //        ExtractFromSolid(solid, meshData, doc, e, transform, globalVertexMap);
        //    }
        //    else if (obj is GeometryInstance gi)
        //    {
        //        // Compose transforms: instance transform then current transform
        //        var giTransform = gi.Transform;
        //        // compose as parent * instance
        //        var composed = transform.Multiply(giTransform);
        //        foreach (GeometryObject inner in gi.GetInstanceGeometry())
        //            ProcessGeometryObject(inner, meshData, doc, e, composed, globalVertexMap);
        //    }
        //}





        private static void ExtractFromSolid(
    Solid solid,
    MeshData meshData,
    Document doc,
    Element e,
    Autodesk.Revit.DB.Transform transform,
    Dictionary<string, int> globalVertexMap)
        {
            const double feetToMeters = 0.3048;

            foreach (Face face in solid.Faces)
            {
                int[] faceColor = { 200, 200, 200 };

                try
                {
                    ElementId matId = face.MaterialElementId;

                    if (matId != ElementId.InvalidElementId)
                    {
                        Material mat = doc.GetElement(matId) as Material;

                        if (mat != null)
                        {
                            faceColor = new int[]
                            {
                                (int)mat.Color.Red,
                                (int)mat.Color.Green,
                                (int)mat.Color.Blue
                            };
                        }
                    }
                }
                catch
                {
                }

                Mesh revitMesh = face.Triangulate();

                for (int i = 0; i < revitMesh.NumTriangles; i++)
                {
                    MeshTriangle tri = revitMesh.get_Triangle(i);

                    int[] faceIndices = new int[3];

                    for (int v = 0; v < 3; v++)
                    {
                        XYZ point = tri.get_Vertex(v);

                        //
                        // Apply transform ONLY if not Identity
                        //
                        if (transform != null &&
                            !transform.IsIdentity)
                        {
                            point = transform.OfPoint(point);
                        }

                        double x = point.X * feetToMeters;
                        double y = point.Y * feetToMeters;
                        double z = point.Z * feetToMeters;

                        string key =
                            $"{Math.Round(x, 6)}_" +
                            $"{Math.Round(y, 6)}_" +
                            $"{Math.Round(z, 6)}";

                        if (!globalVertexMap.TryGetValue(key, out int vertexIndex))
                        {
                            vertexIndex = meshData.Vertices.Count;

                            meshData.Vertices.Add(
                                new[] { x, y, z });

                            globalVertexMap[key] = vertexIndex;
                        }

                        faceIndices[v] = vertexIndex;
                    }

                    //
                    // Skip degenerate triangles
                    //
                    if (faceIndices[0] == faceIndices[1] ||
                        faceIndices[1] == faceIndices[2] ||
                        faceIndices[0] == faceIndices[2])
                    {
                        continue;
                    }

                    meshData.Faces.Add(faceIndices);
                    meshData.FaceColors.Add(faceColor);
                }
            }
        }
        //private static void ExtractFromSolid(Solid solid, MeshData meshData, Document doc, Element e, Autodesk.Revit.DB.Transform transform, Dictionary<string, int> globalVertexMap)
        //{
        //    BoundingBoxXYZ bbox = e.get_BoundingBox(null);

        //    if (bbox == null)
        //        return;

        //    // Unit conversion: Revit units (feet) -> meters
        //    const double feetToMeters = 0.3048;

        //    foreach (Face face in solid.Faces)
        //    {
        //        // Get face material color
        //        int[] faceColor = new[] { 200, 200, 200 };

        //        try
        //        {
        //            var matId = face.MaterialElementId;

        //            if (matId != ElementId.InvalidElementId)
        //            {
        //                var mat = doc.GetElement(matId) as Material;

        //                if (mat != null && mat.Color.IsValid)
        //                {
        //                    faceColor = new[]
        //                    {
        //                (int)mat.Color.Red,
        //                (int)mat.Color.Green,
        //                (int)mat.Color.Blue
        //            };
        //                }
        //            }
        //        }
        //        catch
        //        {
        //        }

        //        Mesh revitMesh = face.Triangulate();

        //        // simple vertex dedupe map for this solid (avoid duplicating vertices across faces)
        //        var vertexIndexMap = new Dictionary<string, int>();

        //        for (int i = 0; i < revitMesh.NumTriangles; i++)
        //        {
        //            var tri = revitMesh.get_Triangle(i);

        //            var indices = new List<int>();

        //            for (int v = 0; v < 3; v++)
        //            {
        //                XYZ p = tri.get_Vertex(v);

        //                // apply instance/world transform if present
        //                if (transform != null)
        //                {
        //                    p = transform.OfPoint(p);
        //                }

        //                // convert units to meters
        //                double px = p.X * feetToMeters;
        //                double py = p.Y * feetToMeters;
        //                double pz = p.Z * feetToMeters;

        //                // round coordinates to avoid tiny floating differences
        //                string key = $"{Math.Round(px, 6)}_{Math.Round(py, 6)}_{Math.Round(pz, 6)}";

        //                if (!vertexIndexMap.TryGetValue(key, out int idx))
        //                {
        //                    // also check global map to reuse vertices across solids
        //                    if (!globalVertexMap.TryGetValue(key, out idx))
        //                    {
        //                        idx = meshData.Vertices.Count;
        //                        meshData.Vertices.Add(new[] { px, py, pz });
        //                        globalVertexMap[key] = idx;
        //                    }
        //                    vertexIndexMap[key] = idx;
        //                }

        //                indices.Add(idx);
        //            }

        //            // skip degenerate triangles (area nearly zero)
        //            var v0 = meshData.Vertices[indices[0]];
        //            var v1 = meshData.Vertices[indices[1]];
        //            var v2 = meshData.Vertices[indices[2]];

        //            double ax = v1[0] - v0[0];
        //            double ay = v1[1] - v0[1];
        //            double az = v1[2] - v0[2];

        //            double bx = v2[0] - v0[0];
        //            double by = v2[1] - v0[1];
        //            double bz = v2[2] - v0[2];

        //            // cross product
        //            double cx = ay * bz - az * by;
        //            double cy = az * bx - ax * bz;
        //            double cz = ax * by - ay * bx;

        //            double area2 = Math.Sqrt(cx * cx + cy * cy + cz * cz);
        //            if (area2 < 1e-6)
        //                continue;

        //            meshData.Faces.Add(new[] { indices[0], indices[1], indices[2] });
        //            meshData.FaceColors.Add(faceColor);
        //        }
        //    }
        //}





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
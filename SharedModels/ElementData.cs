using System.Collections.Generic;

namespace SharedModels
{
    public class ElementData
    {
        // Identity
        public string Id { get; set; }
        public string UniqueId { get; set; }

        // Basic Info
        public string Name { get; set; }
        public string Category { get; set; }
        public string FamilyType { get; set; }
        public string Level { get; set; }

        // Common Parameters
        public double Length { get; set; }
        public double Area { get; set; }
        public double Volume { get; set; }
        public double Height { get; set; }
        public double Width { get; set; }
        public double Thickness { get; set; }
        public double Sill { get; set; }

        // Bounding Box
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MinZ { get; set; }

        public double MaxX { get; set; }
        public double MaxY { get; set; }
        public double MaxZ { get; set; }

        // Color (from Revit material)
        public int ColorR { get; set; } = 200;
        public int ColorG { get; set; } = 200;
        public int ColorB { get; set; } = 200;

        // Geometry
        public MeshData Geometry { get; set; }
            = new MeshData();

        // Curves
        public List<CurveData> Curves { get; set; }
            = new List<CurveData>();

        // Future Parameters
        public Dictionary<string, string> Parameters { get; set; }
            = new Dictionary<string, string>();
        public string MaterialName { get; set; }
    }

    public class CurveData
    {
        public string Type { get; set; }

        public double[] Start { get; set; }
        public double[] End { get; set; }

        public double[] Center { get; set; }
        public double[] Normal { get; set; }

        public double Radius { get; set; }

        public double StartAngle { get; set; }
        public double EndAngle { get; set; }

        public double RadiusY { get; set; }

        public List<double[]> ControlPoints { get; set; }
            = new List<double[]>();
    }
}
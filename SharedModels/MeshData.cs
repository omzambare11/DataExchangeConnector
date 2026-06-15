using System.Collections.Generic;

public class MeshData
{
    public List<double[]> Vertices { get; set; } = new List<double[]>();
    public List<int[]> Faces { get; set; } = new List<int[]>();
    public List<int[]> FaceColors { get; set; } = new List<int[]>(); // R,G,B per face
}
using Autodesk.DataExchange.Core.Enums;
using Autodesk.DataExchange.DataModels;
using Autodesk.DataExchange.SchemaObjects.Units;
using Autodesk.GeometryPrimitives.Data;
using Autodesk.GeometryPrimitives.Data;
using Autodesk.GeometryPrimitives.Data.DX;
using Autodesk.GeometryUtilities.MeshAPI;
using Autodesk.Parameters;
using SharedModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;

namespace SampleConnector
{
    public class CreateExchangeHelper
    {
        private RenderStyle commonRenderStyle = new RenderStyle("Common Render Style", new RGBA(255, 0, 0, 255), 1);

        private static readonly string BrepGeometryFilePath = GetSampleFilePath("nist_ftc_09_asme1_rd.stp");
        private static readonly string MeshGeometryFilePath = GetSampleFilePath("ball.obj");
        private static readonly string IfcGeometryFilePath = GetSampleFilePath("BasinAdvancedBrep.ifc");
        private static readonly string BuiltInParamsFilePath = GetSampleFilePath("BuiltInParams.json");


        /// <summary>
        /// Common render style used across the application.
        /// </summary>
        internal static readonly RenderStyle CommonRenderStyle = new RenderStyle(
            "Sample Render Style",
            new RGBA(255, 0, 0, 255),
            1);


        private static readonly Autodesk.GeometryUtilities.MeshAPI.Mesh SampleMeshApiObject = new Autodesk.GeometryUtilities.MeshAPI.Mesh
        {
            MeshColor = new Color(127, 0, 178, 255),
            Vertices = new List<Vertex>
            {
                new Vertex(-1, -1, -1),
                new Vertex(1, -1, -1),
                new Vertex(1, 1, -1),
                new Vertex(-1, 1, -1),
                new Vertex(-1, -1, 1),
                new Vertex(1, -1, 1),
                new Vertex(1, 1, 1),
                new Vertex(-1, 1, 1)
            },
            Faces = new List<Face>
            {
                new Face { Corners = new List<int> { 0, 2, 1 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 0, 3, 2 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 4, 5, 6 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 4, 6, 7 }, FaceColor = new Color(0, 102, 255, 255) },
                new Face { Corners = new List<int> { 0, 3, 7 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 0, 7, 4 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 1, 5, 6 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 1, 6, 2 }, FaceColor = new Color(255, 76, 255, 255) },
                new Face { Corners = new List<int> { 3, 2, 7 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 2, 6, 7 }, FaceColor = new Color(255, 255, 25, 255) },
                new Face { Corners = new List<int> { 0, 1, 5 }, FaceColor = new Color(255, 255, 255, 255) },
                new Face { Corners = new List<int> { 0, 5, 4 }, FaceColor = new Color(255, 255, 204, 255) }

            }
        };

        /// <summary>
        /// Adds objects with varied geometry types cycling through STP, IFC, OBJ, and MeshAPI.
        /// </summary>
        //public static Task AddVariedGeometryObjects(ElementDataModel dataModel, int numberOfObjects)
        //{
        //    if (dataModel == null) throw new ArgumentNullException(nameof(dataModel));

        //    try
        //    {
        //        string uniquePrefix = GetRandomId();
        //        for (int i = 0; i < numberOfObjects; i++)
        //        {
        //            var element = dataModel.AddElement(CreateElementProperties(
        //                $"Object-{uniquePrefix}-{i + 1}",
        //                $"Object-{uniquePrefix}-{i + 1}"));

        //            var geometry = CreateGeometryByType(i % 4, i);
        //            dataModel.SetElementGeometry(element, new List<ElementGeometry> { geometry });
        //        }

        //        return Task.CompletedTask;
        //    }
        //    catch (Exception ex)
        //    {
        //        Console.WriteLine($"Error adding varied geometry objects: {ex.Message}");
        //        throw;
        //    }
        //}

        /// <summary>
        /// Generates a random unique identifier for naming purposes.
        /// </summary>
        public static string GetRandomId()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 5);
        }

        private static ElementProperties CreateElementProperties(string id, string name)
        {
            return new ElementProperties(id, name, "Generic", "Generic", "Generic Object");
        }

        /// <summary>
        /// Adds a unique string parameter to the specified element.
        /// </summary>
        public static async Task AddUniqueStringParameter(Element element)
        {
            if (element == null) throw new ArgumentNullException(nameof(element));

            var uniqueId = GetRandomId();
            await AddStringParameter(element, uniqueId);
        }

        private static async Task AddStringParameter(Element element, string uniqueId)
        {
            var parameter = new Parameter($"TestString{uniqueId}", "TestStringValue")
            {
                SampleText = "Sample string parameter",
                Description = "Demo string parameter for sample connector",
                ReadOnly = false,
                IsCustomParameter = true,
                GroupID = Group.Graphics.DisplayName()
            };

            await element.CreateInstanceParameterAsync(parameter);
        }

        //TODO: question: do we need to create geometry using files?
        private static ElementGeometry CreateGeometryByType(int geometryType, int index)
        {
            switch (geometryType)
            {
                case 0:
                    return ElementDataModel.CreateFileGeometry(BrepGeometryFilePath, GeometryFormat.Step, CommonRenderStyle);
                case 1:
                    return ElementDataModel.CreateFileGeometry(IfcGeometryFilePath, GeometryFormat.Ifc, CommonRenderStyle);
                case 2:
                    return ElementDataModel.CreateFileGeometry(MeshGeometryFilePath, GeometryFormat.Obj, CommonRenderStyle);
                case 3:
                    return ElementDataModel.CreateMeshGeometry(SampleMeshApiObject, $"MeshAPI-{index}");
                default:
                    throw new ArgumentOutOfRangeException(nameof(geometryType), "Invalid geometry type");
            }
        }


        public void AddPrimitiveGeometries(ElementDataModel data)
        {
            AddPrimitiveLineGeometries(data);
            AddPrimitivePointGeometry(data);
            AddPrimitiveCurveAndSurfaceGeometries(data);
            AddPrimitivePolylineGeometry(data);
        }

        private static string GetSampleFilePath(string fileName)
        {
            return Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty,
                               "SampleInputFiles", fileName);
        }

        private void AddPrimitiveLineGeometries(ElementDataModel data)
        {
            var newElement = data.AddElement(new ElementProperties("Line1", "SampleLine", "Generics", "Generic", "Generic Object"));

            var newBRepElementGeometry = new List<ElementGeometry>();

            GeometryContainer setOfLines = new GeometryContainer();

            Line lineone = new Line(new Point3d { X = 200, Y = 200, Z = 200 }, new Vector3d { X = 100, Y = 400, Z = 300 });
            ParamRange range = new ParamRange
            {
                High = 7.25,
                Low = 0,
                Type = ParamRange.RangeType.Finite
            };
            lineone.Range = range;
            setOfLines.Curves.Add(lineone);

            newBRepElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(setOfLines, commonRenderStyle));
            data.SetElementGeometry(newElement, newBRepElementGeometry);

            var newLineElement2 = data.AddElement(new ElementProperties("Line2", "SampleLine", "Generics", "Generic", "Generic Object"));

            var newlineElementGeometry = new List<ElementGeometry>();

            GeometryContainer settwoOfLines = new GeometryContainer();
            Line linetwo = new Line(new Point3d { X = -53.34, Y = 10.16, Z = 220.98 }, new Vector3d { X = 0, Y = 0, Z = -30.48 });

            linetwo.Range = range;
            settwoOfLines.Curves.Add(linetwo);

            GeometryContainer setthreeOfLines = new GeometryContainer();
            Line linethree = new Line(new Point3d { X = -53.34, Y = 10.16, Z = 220.98 }, new Vector3d { X = 30.48, Y = 5.7, Z = 0 });

            linethree.Range = range;
            setthreeOfLines.Curves.Add(linethree);

            newlineElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(settwoOfLines, commonRenderStyle));
            newlineElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(setthreeOfLines, commonRenderStyle));
            data.SetElementGeometry(newLineElement2, newlineElementGeometry);

        }

        public void AddNISTObject(ElementDataModel data, Element newBRep)
        {
            var newBRepGeometry = new List<ElementGeometry>();
            var filePath = $"{Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)}\\InputStepFile\\cone.stp";
            newBRepGeometry.Add(ElementDataModel.CreateFileGeometry(filePath, GeometryFormat.Step, commonRenderStyle));
            data.SetElementGeometry(newBRep, newBRepGeometry);
        }

        public void AddPrimitivePointGeometry(ElementDataModel data)
        {
            //....Primitive geometry - One Point...
            var newPointElement = data.AddElement(new ElementProperties("Point1", "SamplePoint", "Generics", "Generic", "Point"));
            var newPointElementGeometry = new List<ElementGeometry>();
            DesignPoint point = new DesignPoint(10.0, 10.0, 10.0);
            newPointElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(point, commonRenderStyle));
            data.SetElementGeometry(newPointElement, newPointElementGeometry);

        }
        public void AddPrimitiveCurveAndSurfaceGeometries(ElementDataModel data)
        {
            var circleElement = data.AddElement(new ElementProperties("Circle", "SampleCircle", "CircleGenerics", "CircleGeneric", "CircleElement"));
            var circleElementGeometry = new List<ElementGeometry>();
            var geomContainer = new GeometryContainer();

            AddCurveGeometries(geomContainer);
            AddSurfaceGeometries(geomContainer);

            circleElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(geomContainer, commonRenderStyle));
            data.SetElementGeometry(circleElement, circleElementGeometry);
        }

        private void AddCurveGeometries(GeometryContainer geometryContainer)
        {
            geometryContainer.Curves = new List<Curve>();

            AddCircleGeometries(geometryContainer);

            //Add BCurve
            geometryContainer.Curves.Add(GetBCurveGeometry());

            //Add Ellipse Geometry
            geometryContainer.Curves.Add(GetEllipseGeometry());
        }

        private void AddCircleGeometries(GeometryContainer geometryContainer)
        {
            geometryContainer.Curves.Add(new Circle()
            {
                Center = new Point3d(0, 0, 0),
                Normal = new Vector3d(0, 0, 1),
                Radius = new Vector3d(500, 0, 0)
            });

            //CCW 90degree
            geometryContainer.Curves.Add(new Circle()
            {
                Center = new Point3d(700, 0, 0),
                Normal = new Vector3d(0, 0, 1),
                Radius = new Vector3d(200, 0, 0),
                Range = new ParamRange(ParamRange.RangeType.Finite, 0, 1.5708)
            });

            //CW 90degree
            geometryContainer.Curves.Add(new Circle()
            {
                Center = new Point3d(1000, 0, 0),
                Normal = new Vector3d(0, 0, 1),
                Radius = new Vector3d(200, 0, 0),
                Range = new ParamRange(ParamRange.RangeType.Finite, -1.5708, 0)
            });
        }

        private BCurve GetBCurveGeometry()
        {
            return new BCurve()
            {
                Degree = 3,
                Knots = new List<double>() {
                        0, 0, 0, 0,
                        22.052499319464456,
                        39.56011633518649,
                        61.767382623682536,
                        86.37111048613733, 86.37111048613733, 86.37111048613733, 86.37111048613733
                    },
                ControlPoints = new List<Point3d>()
                {
                    new Point3d(-2117.6323100866352, -578.0819231498238, 0),
                    new Point3d(-1412.0457600104123, -249.06151135811626, 0),
                    new Point3d(-1846.6021471151125, 185.49487574658576, 0),
                    new Point3d(-1223.20576487363, 185.49487574658374, 0),
                    new Point3d(-908.8865372007543, 366.96716645499356, 0),
                    new Point3d(-981.7326274133812, -674.7804577820922, 0),
                    new Point3d(-218.14218928271805, -1030.8485267763535, 0)
                },
                Weights = new List<double>() { 1, 1, 1, 1, 1, 1, 1 }
            };
        }

        private Ellipse GetEllipseGeometry()
        {
            return new Ellipse()
            {
                Center = new Point3d(1300, 0, 0),
                Normal = new Vector3d(0, 0, 1),
                MajorRadius = new Vector3d(500, 0, 0),
                RadiusRatio = 0.7
            };
        }

        private void AddSurfaceGeometries(GeometryContainer geometryContainer)
        {
            geometryContainer.Surfaces = new List<Surface>()
            {
                new Plane()
                {
                    Origin = new Point3d(0, -270.888, 7.8900e-3),
                    Normal = new Vector3d(1, 0, 0),
                    UAxis = new Vector3d(0, 1, 0),
                    URange = new ParamRange(
                        ParamRange.RangeType.Finite,
                        0,
                        2000
                    ),
                    VRange = new ParamRange(
                        ParamRange.RangeType.Finite,
                        0,
                        1000
                    )
                },
                new Plane()
                {
                    Origin = new Point3d(0, -2000, 0),
                    Normal = new Vector3d(1, 0, 0),
                    UAxis = new Vector3d(0, 1, 0),
                    URange = new ParamRange(
                        ParamRange.RangeType.Finite,
                        0,
                        700
                    ),
                }
            };
        }

        public void AddMeshGeometry(ElementDataModel data)
        {
            Autodesk.GeometryUtilities.MeshAPI.Mesh inMemoryMesh = new Autodesk.GeometryUtilities.MeshAPI.Mesh()
            {
                Vertices = new List<Vertex>
                        {
                            new Vertex(0.0, 0.0, 0.0),
                            new Vertex(1.0, 0.0, 0.0),
                            new Vertex(0.0, 1.0, 0.0),
                            new Vertex(1.0, 1.0, 0.0),
                        },
                Faces = new List<Face>
                        {
                            new Face()
                            {
                                Corners = new List<int> { 0, 1, 2 },
                                Normals = new List<Normal>
                                {
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                },
                            },
                            new Face()
                            {
                                Corners = new List<int> { 2, 1, 3 },
                                Normals = new List<Normal>
                                {
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                },
                            },
                        },
            };

            var meshObjWithColor = new Autodesk.GeometryUtilities.MeshAPI.Mesh()
            {
                MeshColor = new Color(229, 51, 51, 255),  // mesh body color
                Vertices = new List<Vertex>
                        {
                            new Vertex(0.0, 0.0, 0.0),
                            new Vertex(1.0, 0.0, 0.0),
                            new Vertex(0.0, 1.0, 0.0),
                            new Vertex(1.0, 1.0, 0.0),
                        },
                Faces = new List<Face>
                        {
                            new Face()
                            {
                                Corners = new List<int> { 0, 1, 2 },
                                Normals = new List<Normal>
                                {
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                },
                                FaceColor = new Color(51, 51, 229, 255),  // face color
                            },
                            new Face()
                            {
                                Corners = new List<int> { 2, 1, 3 },
                                Normals = new List<Normal>
                                {
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                    new Normal(0, 0, 1),
                                },
                                FaceColor = new Color(51, 229, 51, 255),  // face color
                            },
                        },
            };

            var complexMesh = new Autodesk.GeometryUtilities.MeshAPI.Mesh()
            {
                MeshColor = new Color(127, 127, 127, 255),  // mesh body color
                Vertices = new List<Vertex>
                {
                    new Vertex(0.0, 0.0, 0.0),
                    new Vertex(1.0, 0.0, 0.0),
                    new Vertex(0.0, 1.0, 0.0),
                    new Vertex(1.0, 1.0, 0.0),
                    new Vertex(0.0, 0.0, 1.0),
                    new Vertex(1.0, 0.0, 1.0),
                    new Vertex(0.0, 1.0, 1.0),
                    new Vertex(1.0, 1.0, 1.0),
                    new Vertex(0.5, 0.5, 1.5),
                },
                Faces = new List<Face>
                {
                    new Face()
                    {
                        Corners = new List<int> { 0, 1, 2 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(51, 51, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 2, 1, 3 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(51, 229, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 0, 1, 4 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 1, 0),
                            new Normal(0, 1, 0),
                            new Normal(0, 1, 0),
                        },
                        FaceColor = new Color(229, 51, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 1, 5, 4 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 1, 0),
                            new Normal(0, 1, 0),
                            new Normal(0, 1, 0),
                        },
                        FaceColor = new Color(229, 51, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 0, 2, 4 },
                        Normals = new List<Normal>
                        {
                            new Normal(1, 0, 0),
                            new Normal(1, 0, 0),
                            new Normal(1, 0, 0),
                        },
                        FaceColor = new Color(51, 229, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 2, 6, 4 },
                        Normals = new List<Normal>
                        {
                            new Normal(1, 0, 0),
                            new Normal(1, 0, 0),
                            new Normal(1, 0, 0),
                        },
                        FaceColor = new Color(51, 229, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 1, 3, 5 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, -1, 0),
                            new Normal(0, -1, 0),
                            new Normal(0, -1, 0),
                        },
                        FaceColor = new Color(229, 229, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 3, 7, 5 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, -1, 0),
                            new Normal(0, -1, 0),
                            new Normal(0, -1, 0),
                        },
                        FaceColor = new Color(229, 229, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 2, 3, 6 },
                        Normals = new List<Normal>
                        {
                            new Normal(-1, 0, 0),
                            new Normal(-1, 0, 0),
                            new Normal(-1, 0, 0),
                        },
                        FaceColor = new Color(229, 51, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 3, 7, 6 },
                        Normals = new List<Normal>
                        {
                            new Normal(-1, 0, 0),
                            new Normal(-1, 0, 0),
                            new Normal(-1, 0, 0),
                        },
                        FaceColor = new Color(229, 51, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 4, 5, 6 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, -1),
                            new Normal(0, 0, -1),
                            new Normal(0, 0, -1),
                        },
                        FaceColor = new Color(51, 51, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 5, 7, 6 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, -1),
                            new Normal(0, 0, -1),
                            new Normal(0, 0, -1),
                        },
                        FaceColor = new Color(51, 51, 51, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 4, 6, 8 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(127, 127, 127, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 5, 7, 8 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(127, 127, 127, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 6, 7, 8 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(127, 127, 127, 255),  // face color
                    },
                },
            };

            var meshGeom = ElementDataModel.CreateMeshGeometry(meshObjWithColor, "Mesh With Color");
            var meshElement = data.AddElement(new ElementProperties("Mesh1", "SampleMesh", "Mesh", "Mesh", "In memory mesh"));
            data.SetElementGeometry(meshElement, new List<ElementGeometry> { meshGeom });

            var complexMeshGeom = ElementDataModel.CreateMeshGeometry(complexMesh, "Complex Mesh With Color");
            var complexMeshElement = data.AddElement(new ElementProperties("ComplexMesh", "ComplexSampleMesh", "Mesh", "Mesh", "Complex In memory mesh"));
            data.SetElementGeometry(complexMeshElement, new List<ElementGeometry> { complexMeshGeom });
        }

        public void AddElementsForExchangeUpdate(ElementDataModel data)
        {
            //Add Element with BRep Geometry
            var newBRepGeometry = new List<ElementGeometry>();
            var filePath = $"{Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)}\\InputStepFile\\nist_ftc_09_asme1_rd.stp";
            newBRepGeometry.Add(ElementDataModel.CreateFileGeometry(filePath, GeometryFormat.Step, commonRenderStyle));
            var newBRep = data.AddElement(new ElementProperties("0-new", "SampleBrep", "Generics", "Generic", "Non-Generic Object"));
            data.SetElementGeometry(newBRep, newBRepGeometry);

            //Add Element with Mesh Geometry

            var meshObjWithColor = new Autodesk.GeometryUtilities.MeshAPI.Mesh()
            {
                MeshColor = new Color(229, 229, 229, 255),  // mesh body color
                Vertices = new List<Vertex>
                {
                    new Vertex(0.0, 0.0, 0.0),
                    new Vertex(1.0, 0.0, 0.0),
                    new Vertex(0.0, 1.0, 0.0),
                    new Vertex(1.0, 1.0, 0.0),
                },
                Faces = new List<Face>
                {
                    new Face()
                    {
                        Corners = new List<int> { 0, 1, 2 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(51, 51, 229, 255),  // face color
                    },
                    new Face()
                    {
                        Corners = new List<int> { 2, 1, 3 },
                        Normals = new List<Normal>
                        {
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                            new Normal(0, 0, 1),
                        },
                        FaceColor = new Color(229, 229, 51, 255),  // face color
                    },
                },
            };

            var meshGeom = ElementDataModel.CreateMeshGeometry(meshObjWithColor, "Mesh With Color");
            var meshElement = data.AddElement(new ElementProperties("Mesh3", "SampleMesh", "Mesh", "Mesh", "In memory mesh with Color"));
            data.SetElementGeometry(meshElement, new List<ElementGeometry> { meshGeom });
        }

        private void AddPrimitivePolylineGeometry(ElementDataModel dataModel)
        {
            var polyLineElement = dataModel.AddElement(new ElementProperties("Polyline", "SamplePolyline", "PolylineGenerics", "PolylineGeneric", "PolylineElement"));
            var polyLineElementGeometry = new List<ElementGeometry>();
            var geomContainer = new GeometryContainer()
            {
                Curves = new List<Curve>()
                {
                    new Polyline()
                    {
                        Range = new ParamRange(ParamRange.RangeType.Finite, 0.0, 2.0),
                        Closed = false,
                        Points = new List<Point3d>()
                        {
                            new Point3d(12.5, 4, 0),
                            new Point3d(4.5, 4, 0),
                            new Point3d(11.25, 0, 0)
                        },
                    },
                },
            };

            polyLineElementGeometry.Add(ElementDataModel.CreatePrimitiveGeometry(geomContainer, commonRenderStyle));
            dataModel.SetElementGeometry(polyLineElement, polyLineElementGeometry);
        }




        public static Autodesk.GeometryUtilities.MeshAPI.Mesh CreateBoxMesh(
            double minX,
            double minY,
            double minZ,
            double maxX,
            double maxY,
            double maxZ)
        {
            return new Autodesk.GeometryUtilities.MeshAPI.Mesh
            {
                Vertices = new List<Vertex>
        {
            new Vertex(minX,minY,minZ),
            new Vertex(maxX,minY,minZ),
            new Vertex(maxX,maxY,minZ),
            new Vertex(minX,maxY,minZ),

            new Vertex(minX,minY,maxZ),
            new Vertex(maxX,minY,maxZ),
            new Vertex(maxX,maxY,maxZ),
            new Vertex(minX,maxY,maxZ)
        },

                Faces = new List<Face>
        {
            new Face(){Corners=new List<int>{0,1,2}},
            new Face(){Corners=new List<int>{0,2,3}},

            new Face(){Corners=new List<int>{4,5,6}},
            new Face(){Corners=new List<int>{4,6,7}},

            new Face(){Corners=new List<int>{0,1,5}},
            new Face(){Corners=new List<int>{0,5,4}},

            new Face(){Corners=new List<int>{1,2,6}},
            new Face(){Corners=new List<int>{1,6,5}},

            new Face(){Corners=new List<int>{2,3,7}},
            new Face(){Corners=new List<int>{2,7,6}},

            new Face(){Corners=new List<int>{3,0,4}},
            new Face(){Corners=new List<int>{3,4,7}}
        }
            };
        }


        /// <summary>
        /// Adds all elements (walls, doors, windows, floors, curves, etc.)
        /// from ExchangeContext into the data model.
        /// </summary>

        public static async Task AddAllElements(ElementDataModel dataModel)
        {
            foreach (var elementData in ExchangeContext.Elements)
            {
                try
                {
                    var element = dataModel.AddElement(new ElementProperties(
                        elementData.Id,
                        elementData.Name,
                        elementData.Category,
                        elementData.FamilyType ?? elementData.Category,
                        "Generic Object"));

                    var geometries = new List<ElementGeometry>();

                    // solid mesh geometry
                    if (elementData.Geometry?.Vertices?.Count > 0)
                    {
                        var mesh = CreateBoxMesh(
                            elementData.MinX,
                            elementData.MinY,
                            elementData.MinZ,
                            elementData.MaxX,
                            elementData.MaxY,
                            elementData.MaxZ);

                        geometries.Add(
                            ElementDataModel.CreateMeshGeometry(
                                mesh,
                                elementData.Name));
                    }

                    if (geometries.Count > 0)
                        dataModel.SetElementGeometry(element, geometries);

                    await AddElementParameters(element, elementData);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Skipping element {elementData.Id} ({elementData.Category}): {ex.Message}");
                }
            }

            MessageBox.Show(
               $"Final EDM Elements = {dataModel.Elements.Count()}");
        }

        // Maps category name to a mesh color
        private static Color CategoryColor(string category)
        {
            switch (category)
            {
                case "Walls": return new Color(200, 200, 200, 255); // light grey
                case "Doors": return new Color(139, 90, 43, 255); // brown
                case "Windows": return new Color(173, 216, 230, 255); // light blue
                case "Floors": return new Color(180, 180, 140, 255); // tan
                case "Ceilings": return new Color(240, 240, 240, 255); // white
                case "Roofs": return new Color(160, 82, 45, 255); // sienna
                case "Columns": return new Color(128, 128, 128, 255); // grey
                default: return new Color(100, 149, 237, 255); // cornflower blue
            }
        }

        // Generates a uniform open knot vector for a B-spline
        private static List<double> GenerateUniformKnots(int controlPointCount, int degree)
        {
            int knotCount = controlPointCount + degree + 1;
            var knots = new List<double>();

            for (int i = 0; i < knotCount; i++)
            {
                if (i <= degree)
                    knots.Add(0);
                else if (i >= knotCount - degree - 1)
                    knots.Add(1);
                else
                    knots.Add((double)(i - degree) / (controlPointCount - degree));
            }

            return knots;
        }

    private static async Task AddElementParameters(Element element, ElementData elem)
        {
            var paramValues = new Dictionary<string, string>
    {
        { "Category",   elem.Category          ?? "" },
        { "FamilyType", elem.FamilyType         ?? "" },
        { "Level",      elem.Level              ?? "" },
        { "Length",     elem.Length.ToString("F4") },
        { "Area",       elem.Area.ToString("F4")   },
        { "Volume",     elem.Volume.ToString("F4") },
        { "Height",     elem.Height.ToString("F4") },
        { "Width",      elem.Width.ToString("F4")  },
    };

            foreach (var kv in paramValues)
            {
                var param = new Parameter(kv.Key, kv.Value)
                {
                    ReadOnly = false,
                    IsCustomParameter = true,
                    SampleText = kv.Value,
                    Description = $"Revit parameter: {kv.Key}",
                    GroupID = Group.IdentityData.DisplayName()
                };
                await element.CreateInstanceParameterAsync(param);
            }
        }
    }
}

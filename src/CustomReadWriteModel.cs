namespace SampleConnector
{
    using Autodesk.DataExchange.BaseModels;
    using Autodesk.DataExchange.Core;
    using Autodesk.DataExchange.Core.Enums;
    using Autodesk.DataExchange.Core.Events;
    using Autodesk.DataExchange.Core.Models;
    using Autodesk.DataExchange.DataModels;
    using Autodesk.DataExchange.Interface;
    using Autodesk.DataExchange.Models;
    using Autodesk.DataExchange.ProgressManager.Enums;
    using Autodesk.DataExchange.UI.Core.Interfaces;
    using Autodesk.Parameters;
    using OneOf.Types;
    using RevitConnector.Logging;
    using SharedModels;
    using System.Diagnostics;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Windows;
    using SeverityEnum = Autodesk.DataExchange.UI.Core.Enums.Severity;

    class CustomReadWriteModel : BaseReadWriteExchangeModel
    {
        private IInteropBridge bridge;
        internal IInteropBridge Bridge
        {
            get => bridge;
            set
            {
                bridge = value;
                RevitConnector.Logging.ConnectorLogger.Info($"Bridge assigned: {bridge?.GetType().Name}");
            }
        }

        private string currentRevision;
        private ElementDataModel currentElementDataModel;
        private GeometryConfiguration geometryConfiguration;

        public CustomReadWriteModel(IClient client) : base(client)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"CustomReadWriteModel created with client={client?.GetType().Name}");
            AfterCreateExchange += AfterCreateExchangeAction;
            RevitConnector.Logging.ConnectorLogger.Info("AfterCreateExchange handler attached");
            GetLatestExchangeDetails += GetLatestExchangeDataAsync;
            RevitConnector.Logging.ConnectorLogger.Info("GetLatestExchangeDetails handler attached");
        }

        private List<DataExchange> localStorage = new List<DataExchange>();
        private const int ViewableGenerationDelayMs = 5000;

        public override async Task<List<DataExchange>> GetExchangesAsync(ExchangeSearchFilter exchangeSearchFilter)
        {
            RevitConnector.Logging.ConnectorLogger.Info("GetExchangesAsync start");
            localStorage = await GetValidExchangesAsync(exchangeSearchFilter, localStorage);
            RevitConnector.Logging.ConnectorLogger.Info($"GetExchangesAsync returning {localStorage?.Count ?? 0} exchanges");
            //localStorage.Clear();
            return localStorage;
        }

        public override async Task<DataExchange> GetExchangeAsync(DataExchangeIdentifier dataExchangeIdentifier)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"GetExchangeAsync start for ExchangeId={dataExchangeIdentifier?.ExchangeId}");
            var response = await base.GetExchangeAsync(dataExchangeIdentifier);
            RevitConnector.Logging.ConnectorLogger.Info($"GetExchangeAsync fetched ExchangeId={response?.ExchangeID}");
            if (response != null && localStorage.Find(item => item.ExchangeID == response.ExchangeID) == null)
            {
                response.IsExchangeFromRead = true;
                localStorage.Add(response);
                RevitConnector.Logging.ConnectorLogger.Info($"GetExchangeAsync added ExchangeId={response.ExchangeID} to localStorage");
            }
            return response;
        }

        public async Task GetLatestExchangeDataAsync(GetLatestExchangeDetailsEventArgs arg)
        {
            var exchangeItem = arg.ExchangeItem;
            RevitConnector.Logging.ConnectorLogger.Info($"GetLatestExchangeDataAsync start for '{exchangeItem?.Name}' (ExchangeID={exchangeItem?.ExchangeID})");
            var progressManager = this.Client.ProgressStepsManager;
            var fetchExchangeStep = progressManager.GetProgressStep(ProgressStepId.FetchExchange);
            fetchExchangeStep.SubSteps = 2;

            this.Bridge?.SendNotification($"Downloading '{exchangeItem.Name}'", SeverityEnum.Info, 5000);
            var exchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);

            try
            {
                RevitConnector.Logging.ConnectorLogger.Info($"Processing revisions for '{exchangeItem?.Name}'");
                await this.ProcessExchangeRevisions(exchangeIdentifier, exchangeItem);


                await this.DownloadExchangeGeometry(exchangeIdentifier);
                this.Bridge?.SendNotification($"Successfully downloaded '{exchangeItem.Name}'", SeverityEnum.Success, 0);
                await this.UpdateLocalExchange(exchangeItem);

                RevitConnector.Logging.ConnectorLogger.Info($"GetLatestExchangeDataAsync completed for '{exchangeItem?.Name}'");
            }
            catch (Exception e)
            {
                this.Bridge?.SendNotification($"Failed to download '{exchangeItem.Name}'", SeverityEnum.Error, 0);
                RevitConnector.Logging.ConnectorLogger.Error(e);
            }
        }

        private async Task DownloadExchangeGeometry(DataExchangeIdentifier exchangeIdentifier)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"DownloadExchangeGeometry start for ExchangeId={exchangeIdentifier?.ExchangeId}");
            var stepFilePath = this.Client.DownloadCompleteExchangeAsSTEP(exchangeIdentifier);
            var objFilePath = this.Client.DownloadCompleteExchangeAsOBJ(
                exchangeIdentifier.ExchangeId,
                exchangeIdentifier.CollectionId);
            RevitConnector.Logging.ConnectorLogger.Info($"Downloaded geometry files: STEP='{stepFilePath}', OBJ='{objFilePath}'");
            var downloadExchangeDataStep = this.Client.ProgressStepsManager.GetProgressStep(ProgressStepId.DownloadExchangeData);
            downloadExchangeDataStep?.MarkAsComplete();
            RevitConnector.Logging.ConnectorLogger.Info("DownloadExchangeGeometry completed");
        }

        private async Task ProcessExchangeRevisions(DataExchangeIdentifier exchangeIdentifier, ExchangeItem exchangeItem)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"ProcessExchangeRevisions start for ExchangeId={exchangeIdentifier?.ExchangeId}");
            var revResponse = await this.Client.GetExchangeRevisionsAsync(exchangeIdentifier);
            var revisions = revResponse.Value;
            var latestRevisionId = revisions.First().Id;
            var newerRevisions = new List<string>();

            RevitConnector.Logging.ConnectorLogger.Info($"Found {revisions.Count()} revisions. Latest={latestRevisionId}");

            if (!string.IsNullOrEmpty(this.currentRevision) && this.currentRevision == latestRevisionId)
            {
                RevitConnector.Logging.ConnectorLogger.Info("No new revisions to process");
                return;
            }

            var fetchExchangeStep = this.Client.ProgressStepsManager.GetProgressStep(ProgressStepId.FetchExchange);
            fetchExchangeStep?.UpdateProgress();
            ElementDataModel data = await this.GetOrUpdateElementData(exchangeIdentifier, latestRevisionId, revisions, newerRevisions);
            fetchExchangeStep?.MarkAsComplete();
            await this.AnalyzeExchangeElements(data, newerRevisions);
            RevitConnector.Logging.ConnectorLogger.Info("ProcessExchangeRevisions completed");
        }

        private async Task AnalyzeExchangeElements(ElementDataModel data, List<string> newerRevisions)
        {
            var wallElements = data.Elements.Where(element => element.Category == "Walls").ToList();
            var addedElements = data.GetCreatedElements(newerRevisions);
            var modifiedElements = data.GetModifiedElements(newerRevisions);
            var deletedElements = data.GetDeletedElements(newerRevisions);
            var geometries = await data.GetElementGeometriesAsync(data.Elements);
            RevitConnector.Logging.ConnectorLogger.Info(
                $"Analysis: {wallElements.Count} walls, {addedElements.Count()} added, {modifiedElements.Count()} modified, {deletedElements.Count()} deleted");
            RevitConnector.Logging.ConnectorLogger.Info($"Loaded {geometries.Count()} geometries for analysis");
        }

        private async Task<ElementDataModel> GetOrUpdateElementData(
            DataExchangeIdentifier exchangeIdentifier,
            string latestRevisionId,
            IEnumerable<ExchangeRevision> revisions,
            List<string> newerRevisions)
        {
            ElementDataModel data;
            if (this.currentElementDataModel == null)
            {
                var response = await this.Client.GetElementDataModelAsync(exchangeIdentifier);
                this.currentElementDataModel = response.Value;
                this.currentRevision = latestRevisionId;
                data = this.currentElementDataModel;
                newerRevisions.Add(latestRevisionId);
                    RevitConnector.Logging.ConnectorLogger.Info($"Loaded initial ElementDataModel. Elements={data.Elements.Count()} LatestRevision={latestRevisionId}");
            }
            else
            {
                var response = await this.Client.RetrieveLatestExchangeDataAsync(this.currentElementDataModel);
                var newRevision = response.Value;
                if (!string.IsNullOrEmpty(newRevision))
                {
                    foreach (var revision in revisions)
                    {
                        if (revision.Id == this.currentRevision) break;
                        newerRevisions.Add(revision.Id);
                    }
                    this.currentRevision = newRevision;
                        RevitConnector.Logging.ConnectorLogger.Info($"Delta update detected. NewRevision={newRevision}. NewerRevisions={newerRevisions.Count}");
                }
                data = ElementDataModel.Create(Client);
            }
            return data;
        }

        public void AfterCreateExchangeAction(object sender, AfterCreateExchangeEventArgs e)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"AfterCreateExchangeAction invoked for ExchangeId={e?.DataExchange?.ExchangeID}");
            this.localStorage.Add(e.DataExchange);

            _ = Task.Run(async () =>
            {
                await Task.Delay(8000);
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    try
                    {
#pragma warning disable CS0618
                        await this.Client.GenerateViewableAsync(
                            e.DataExchange.ExchangeID,
                            e.DataExchange.CollectionID);
#pragma warning restore CS0618
                        RevitConnector.Logging.ConnectorLogger.Info($"Viewable generated on attempt {attempt}");
                        break;
                    }
                    catch (Exception retryEx)
                    {
                        RevitConnector.Logging.ConnectorLogger.Error($"Viewable attempt {attempt} failed: {retryEx.Message}");
                        if (attempt < 3) await Task.Delay(5000);
                    }
                }
            });
        }

        public void AfterUpdateExchange(ExchangeDetails exchange)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"AfterUpdateExchange invoked for ExchangeId={exchange?.ExchangeID}");
            var dataExchange = localStorage.FirstOrDefault(exchangeItem => exchangeItem.ExchangeID == exchange.ExchangeID);
            if (dataExchange != null)
            {
                dataExchange.Updated = exchange.LastModifiedTime;
                dataExchange.FileVersionId = exchange.FileVersionUrn;
            }
            _sDKOptions.Storage.Add("LocalExchanges", localStorage);
            _sDKOptions.Storage.Save();
        }

        public override List<DataExchange> GetCachedExchanges()
        {
            return this.localStorage?.ToList() ?? new List<DataExchange>();
        }

        public override async Task UpdateExchangeAsync(ExchangeItem exchangeItem, CancellationToken cancellationToken = default)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"UpdateExchangeAsync start for '{exchangeItem?.Name}' (ExchangeID={exchangeItem?.ExchangeID})");
            try
            {
                var dataExchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);
                var response = await this.Client.GetElementDataModelAsync(dataExchangeIdentifier);

                this.currentElementDataModel = response.Value;

                ConnectorLogger.Info("BuildElementDataModel START");

                // Build the ElementDataModel and pass exchange identifiers so parameter creation can register tasks
                ElementDataModel elementDataModel = await this.BuildElementDataModel(dataExchangeIdentifier.ExchangeId, dataExchangeIdentifier.CollectionId);

                // Log built ElementDataModel details for diagnostics (use reflection on SDK Element objects)
                try
                {
                    int elemCount = elementDataModel?.Elements?.Count() ?? 0;
                    ConnectorLogger.Info($"Built ElementDataModel: Elements={elemCount}");
                    int sampleLimit = Math.Min(10, elemCount);
                    foreach (var el in elementDataModel.Elements.Take(sampleLimit))
                    {
                        try
                        {
                            var geomObj = el.GetType().GetProperty("Geometry")?.GetValue(el);
                            int vcount = 0;
                            int fcount = 0;
                            if (geomObj != null)
                            {
                                var verts = geomObj.GetType().GetProperty("Vertices")?.GetValue(geomObj) as System.Collections.ICollection;
                                var faces = geomObj.GetType().GetProperty("Faces")?.GetValue(geomObj) as System.Collections.ICollection;
                                vcount = verts?.Count ?? 0;
                                fcount = faces?.Count ?? 0;
                            }

                            var id = GetPropString(el, "Id") ?? GetPropString(el, "id") ?? "";
                            var name = GetPropString(el, "Name") ?? GetPropString(el, "name") ?? "";
                            var category = GetPropString(el, "Category") ?? GetPropString(el, "category") ?? "";

                            ConnectorLogger.Info($"ElementDump: Id={id} Name='{name}' Category={category} Vertices={vcount} Faces={fcount}");

                            if (vcount > 0 && geomObj != null)
                            {
                                try
                                {
                                    var verts = geomObj.GetType().GetProperty("Vertices")?.GetValue(geomObj) as System.Collections.IEnumerable;
                                    var samples = new List<string>();
                                    int taken = 0;
                                    foreach (var vv in verts)
                                    {
                                        if (taken++ >= 3) break;
                                        // expect vv to be an array or object with X/Y/Z
                                        if (vv is double[] arr && arr.Length >= 3)
                                        {
                                            samples.Add($"[{Math.Round(arr[0],6)},{Math.Round(arr[1],6)},{Math.Round(arr[2],6)}]");
                                        }
                                        else
                                        {
                                            try
                                            {
                                                var px = vv.GetType().GetProperty("X")?.GetValue(vv);
                                                var py = vv.GetType().GetProperty("Y")?.GetValue(vv);
                                                var pz = vv.GetType().GetProperty("Z")?.GetValue(vv);
                                                if (px != null && py != null && pz != null)
                                                {
                                                    samples.Add($"[{Math.Round(Convert.ToDouble(px),6)},{Math.Round(Convert.ToDouble(py),6)},{Math.Round(Convert.ToDouble(pz),6)}]");
                                                }
                                            }
                                            catch { }
                                        }
                                    }

                                    if (samples.Count > 0)
                                        ConnectorLogger.Info($"ElementSampleVertices: Id={id} Samples={string.Join(";", samples)}");
                                }
                                catch { }
                            }
                        }
                        catch (Exception inner)
                        {
                            ConnectorLogger.Warning($"Failed to inspect element via reflection: {inner.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    ConnectorLogger.Error($"ElementDataModel diagnostic logging failed: {ex.Message}");
                }

                ConnectorLogger.Info("BuildElementDataModel DONE");

                // Guard: avoid uploading empty models
                if (elementDataModel == null || !elementDataModel.Elements.Any())
                {
                    RevitConnector.Logging.ConnectorLogger.Warning($"Aborting UpdateExchangeAsync: no elements to upload for ExchangeId={exchangeItem?.ExchangeID}");
                    this.Bridge?.SendNotification($"No geometry to upload for '{exchangeItem?.Name}'", SeverityEnum.Warning, 5000);
                    return;
                }

                ConnectorLogger.Info("SyncExchangeDataAsync START");

                // Dump a JSON summary of the ElementDataModel for diagnostics
                try
                {
                    var summary = new
                    {
                        Elements = elementDataModel.Elements.Select(el => new
                        {
                            Id = GetPropString(el, "Id") ?? GetPropString(el, "id"),
                            Name = GetPropString(el, "Name") ?? GetPropString(el, "name"),
                            Category = GetPropString(el, "Category") ?? GetPropString(el, "category"),
                            Vertices = (int?) (el.GetType().GetProperty("Geometry")?.GetValue(el) is object g &&
                                g.GetType().GetProperty("Vertices")?.GetValue(g) is System.Collections.ICollection vc ? vc.Count : 0),
                            Faces = (int?) (el.GetType().GetProperty("Geometry")?.GetValue(el) is object gg &&
                                gg.GetType().GetProperty("Faces")?.GetValue(gg) is System.Collections.ICollection fc ? fc.Count : 0)
                        })
                    };

                    // Use simple string formatting to avoid new package dependencies
                    var elems = string.Join(", ", summary.Elements.Select(x => $"Id={x.Id} Name={x.Name} Cat={x.Category} Verts={x.Vertices} Faces={x.Faces}"));
                    ConnectorLogger.Info($"ElementDataModelSummary: {elems}");
                }
                catch (Exception ex)
                {
                    ConnectorLogger.Error($"Failed to create ElementDataModel summary: {ex.Message}");
                }

                var syncResult = await this.Client.SyncExchangeDataAsync(
                    dataExchangeIdentifier,
                    elementDataModel);
                ConnectorLogger.Info("SyncExchangeDataAsync DONE");
                ConnectorLogger.Info($"Elements Uploaded = {elementDataModel.Elements.Count()}");

                await this.GenerateViewableAsync(exchangeItem);

                // After triggering viewable generation, wait for ACC to process the exchange so viewer will show geometry
                try
                {
                    RevitConnector.Logging.ConnectorLogger.Info($"Waiting for exchange processing for ExchangeId={exchangeItem.ExchangeID}");
                    await WaitForExchangeProcessing(dataExchangeIdentifier, 90);
                    RevitConnector.Logging.ConnectorLogger.Info($"Exchange processing wait completed for ExchangeId={exchangeItem.ExchangeID}");
                    // Refresh details once processing finishes
                    await this.UpdateExchangeDetailsAsync(exchangeItem);
                }
                catch (Exception ex)
                {
                    RevitConnector.Logging.ConnectorLogger.Error($"Error while waiting for exchange processing: {ex}");
                }
            }
            catch (Exception e)
            {
                this.HandleUpdateError(e, exchangeItem.Name);
                throw;
            }
            finally
            {
                _ = Task.Run(async () => await this.UpdateExchangeDetailsAsync(exchangeItem));
            }
        }

        private async Task<bool> WaitForExchangeProcessing(DataExchangeIdentifier exchangeIdentifier, int timeoutSeconds = 60)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int attempt = 0;
            var pollIntervalMs = 5000;

            while (sw.Elapsed.TotalSeconds < timeoutSeconds)
            {
                attempt++;
                try
                {
                    RevitConnector.Logging.ConnectorLogger.Info($"Polling exchange details (attempt {attempt}) for ExchangeId={exchangeIdentifier?.ExchangeId}");
                    var resp = await this.Client.GetExchangeDetailsAsync(exchangeIdentifier);
                    var details = resp.Value;
                    if (details != null)
                    {
                        // Heuristic: consider processed when FileVersionUrn is present
                        if (!string.IsNullOrEmpty(details.FileVersionUrn))
                        {
                            RevitConnector.Logging.ConnectorLogger.Info($"Exchange details indicate file version present: {details.FileVersionUrn}");
                            return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    RevitConnector.Logging.ConnectorLogger.Warning($"Poll attempt {attempt} failed: {ex.Message}");
                }

                await Task.Delay(pollIntervalMs);
            }

            RevitConnector.Logging.ConnectorLogger.Warning($"WaitForExchangeProcessing timed out after {timeoutSeconds}s for ExchangeId={exchangeIdentifier?.ExchangeId}");
            return false;
        }

        private static DataExchangeIdentifier CreateDataExchangeIdentifier(ExchangeItem exchangeItem)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"CreateDataExchangeIdentifier for ExchangeId={exchangeItem?.ExchangeID}");
            return new DataExchangeIdentifier
            {
                ExchangeId = exchangeItem.ExchangeID,
                CollectionId = exchangeItem.ContainerID,
                HubId = exchangeItem.HubId,
            };
        }

        private async Task<ElementDataModel> PrepareElementDataModel(ExchangeItem exchangeItem)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"PrepareElementDataModel start for ExchangeId={exchangeItem?.ExchangeID}");
            return await this.BuildElementDataModel();
        }

        [Obsolete]
        private async Task GenerateViewableAsync(ExchangeItem exchangeItem)
        {
            await Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(ViewableGenerationDelayMs);
                    await this.Client.GenerateViewableAsync(exchangeItem.ExchangeID, exchangeItem.ContainerID);
                }
                catch (Exception ex)
                {
                    this._sDKOptions?.Logger?.Error(ex);
                    RevitConnector.Logging.ConnectorLogger.Error(ex);
                    throw;
                }
            });
        }

        private void HandleUpdateError(Exception exception, string exchangeName)
        {
            RevitConnector.Logging.ConnectorLogger.Error($"Update failed '{exchangeName}': {exception.Message}");
            System.Windows.MessageBox.Show(exception.Message, "Update Error",
                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }

        private async Task UpdateExchangeDetailsAsync(ExchangeItem exchangeItem)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"UpdateExchangeDetailsAsync start for ExchangeId={exchangeItem?.ExchangeID}");
            try
            {
                var dataExchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);
                var response = await this.Client.GetExchangeDetailsAsync(dataExchangeIdentifier);
                var exchangeDetails = response.Value;
                if (exchangeDetails != null)
                {
                    exchangeItem.FileVersion = exchangeDetails.FileVersionUrn;
                    exchangeItem.LastModified = exchangeDetails.LastModifiedTime;
                    this.AfterUpdateExchange(exchangeDetails);
                }
            }
            catch (Exception ex)
            {
                RevitConnector.Logging.ConnectorLogger.Error($"UpdateExchangeDetails failed: {ex.Message}");
            }
        }

        // ── single method used by both Create and Update ──────────────────────
        private async Task<ElementDataModel> BuildElementDataModel(string exchangeId = null, string collectionId = null)
        {
            var elementDataModel = ElementDataModel.Create(Client);

            RevitConnector.Logging.ConnectorLogger.Info(
                $"BuildElementDataModel start — {ExchangeContext.Elements.Count} elements");

            foreach (var elem in ExchangeContext.Elements)
            {
                try
                {
                    var element = elementDataModel.AddElement(
                        new ElementProperties(
                            elem.Id,
                            elem.Name,
                            elem.Category,
                            elem.FamilyType ?? elem.Category,
                            "Generic Object"));

                    var mesh = new Autodesk.GeometryUtilities.MeshAPI.Mesh
                    {
                        MeshColor = new Autodesk.GeometryUtilities.MeshAPI.Color(
                            elem.ColorR, elem.ColorG, elem.ColorB, 255),
                        Vertices = new List<Autodesk.GeometryUtilities.MeshAPI.Vertex>(),
                        Faces = new List<Autodesk.GeometryUtilities.MeshAPI.Face>()
                    };

                    foreach (var v in elem.Geometry.Vertices)mesh.Vertices.Add(new Autodesk.GeometryUtilities.MeshAPI.Vertex(v[0], v[1], v[2]));

                    for (int fi = 0; fi < elem.Geometry.Faces.Count; fi++)
                    {
                        var f = elem.Geometry.Faces[fi];
                        var face = new Autodesk.GeometryUtilities.MeshAPI.Face
                        {
                            Corners = new List<int> { f[0], f[1], f[2] }
                        };

                        if (elem.Geometry.FaceColors != null && fi < elem.Geometry.FaceColors.Count)
                        {

                            var fc = elem.Geometry.FaceColors[fi];face.FaceColor = new Autodesk.GeometryUtilities.MeshAPI.Color(fc[0], fc[1], fc[2], 255);
                            
                        }
                        

                        mesh.Faces.Add(face);
                    }

                    ConnectorLogger.Info($"Element={elem.Id} " + $"Verts={mesh.Vertices.Count} " + $"Faces={mesh.Faces.Count}");

                    if (mesh.Vertices.Count > 0)
                    {
                        var geom = ElementDataModel.CreateMeshGeometry(mesh, elem.Name);

                        elementDataModel.SetElementGeometry(
                            element,
                            new List<ElementGeometry> { geom });

                        ConnectorLogger.Info(
                            $"Geometry Assigned => {elem.Id} " +
                            $"Verts={mesh.Vertices.Count} Faces={mesh.Faces.Count}");
                    }

                    await AddRevitParameters(element, elem, exchangeId, collectionId);

                }
                catch (Exception ex)
                {
                    RevitConnector.Logging.ConnectorLogger.Error(
                        $"Element failed: {elem.Id} ({elem.Category}): {ex.Message}");
                }

            }

            RevitConnector.Logging.ConnectorLogger.Info(
                $"BuildElementDataModel done — {elementDataModel.Elements.Count()} elements");



            return elementDataModel;
        }

        // Publish current ExchangeContext to an existing exchange (upload model + trigger viewable)
        public async Task PublishToExchangeAsync(string exchangeId, string collectionId, bool waitForProcessing = true)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"PublishToExchangeAsync start ExchangeId={exchangeId} CollectionId={collectionId}");

            try
            {
                // Build ElementDataModel from current ExchangeContext
                var elementDataModel = await BuildElementDataModel(exchangeId, collectionId);

                if (elementDataModel == null || !elementDataModel.Elements.Any())
                {
                    RevitConnector.Logging.ConnectorLogger.Warning("PublishToExchangeAsync: no elements to publish");
                    return;
                }

                var identifier = new DataExchangeIdentifier
                {
                    ExchangeId = exchangeId,
                    CollectionId = collectionId
                };

                RevitConnector.Logging.ConnectorLogger.Info("Uploading element data model to ACC...");
                await this.Client.SyncExchangeDataAsync(identifier, elementDataModel);

                RevitConnector.Logging.ConnectorLogger.Info("Triggering viewable generation...");
#pragma warning disable CS0618
                await this.Client.GenerateViewableAsync(identifier.ExchangeId, identifier.CollectionId);
#pragma warning restore CS0618

                if (waitForProcessing)
                {
                    RevitConnector.Logging.ConnectorLogger.Info("Waiting for exchange processing to complete...");
                    await WaitForExchangeProcessing(identifier, 180);
                    RevitConnector.Logging.ConnectorLogger.Info("PublishToExchangeAsync completed processing wait");
                }
            }
            catch (Exception ex)
            {
                RevitConnector.Logging.ConnectorLogger.Error($"PublishToExchangeAsync failed: {ex.Message}");
                throw;
            }
        }

        private async Task<ElementDataModel> CreateInitialExchangeData()
        {
            return await BuildElementDataModel();
        }

        private async Task<ElementDataModel> UpdateExistingExchangeData()
        {
            return await BuildElementDataModel();
        }

        // ── parameters ────────────────────────────────────────────────────────
        private static async Task AddRevitParameters(
    Element element,
    ElementData data,
    string exchangeId = null,
    string collectionId = null)
        {
            try
            {
                ConnectorLogger.Info($"PARAM TEST START : {data.Id}");

                var param = new Parameter(
                    "TestParam",
                    "Hello");

                var result = await element.CreateInstanceParameterAsync(param);

                ConnectorLogger.Info(
                    $"PARAM TEST SUCCESS : SchemaId={result?.SchemaId}");
            }
            catch (Exception ex)
            {
                ConnectorLogger.Error(
                    $"PARAM TEST FAILED : {ex}");
            }
        }
        //private static async Task AddRevitParameters(Element element, ElementData data, string exchangeId = null, string collectionId = null)
        //{
        //    var parameters = new Dictionary<string, string>();

        //    if (!string.IsNullOrEmpty(data.Category))
        //        parameters["Category"] = data.Category;

        //    ConnectorLogger.Info($"AddRevitParameters start for ElementId={data.Id} ElementName={data.Name} ParamsCount={parameters.Count}");
        //    foreach (var kv in parameters)
        //    {
        //        var paramName = $"Category_{data.Id}";
        //        try
        //        {
        //            ConnectorLogger.Info($"Creating parameter for element {data.Id}: Name={paramName} Value={kv.Value}");

        //            IParameter param = CreateSdkParameter(
        //                paramName,
        //                kv.Value,
        //                "General");

        //            await element.CreateInstanceParameterAsync(param);

        //            ConnectorLogger.Info($"Created Param => {paramName} for ElementId={data.Id}");
        //        }
        //        catch (Exception ex)
        //        {
        //            ConnectorLogger.Error(ex);
        //            ConnectorLogger.Error($"Failed creating param {paramName} for ElementId={data.Id}: {ex.Message}");
        //        }
        //    }
        //    ConnectorLogger.Info($"AddRevitParameters completed for ElementId={data.Id}");

        //}

        private async Task UpdateLocalExchange(ExchangeItem exchangeItem)
        {
            RevitConnector.Logging.ConnectorLogger.Info($"UpdateLocalExchange start for ExchangeId={exchangeItem?.ExchangeID}");
            var dataExchangeIdentifier = new DataExchangeIdentifier
            {
                CollectionId = exchangeItem.ContainerID,
                ExchangeId = exchangeItem.ExchangeID,
                HubId = exchangeItem.HubId,
            };

            DataExchange exchange = await base.GetExchangeAsync(dataExchangeIdentifier);
            if (exchange != null)
            {
                exchangeItem.FileVersion = exchange.FileVersionId;
                exchangeItem.LastModified = exchange.Updated;
            }

            var localExchange = localStorage.FirstOrDefault(item => item.ExchangeID == exchange.ExchangeID);
            if (localExchange != null)
            {
                if (localExchange.FileVersionId != exchange.FileVersionId)
                    localExchange.FileVersionId = exchange.FileVersionId;
                if (localExchange.Updated != exchange.Updated)
                    localExchange.Updated = exchange.Updated;
                RevitConnector.Logging.ConnectorLogger.Info($"UpdateLocalExchange updated localStorage ExchangeId={exchange.ExchangeID} FileVersion={exchange.FileVersionId}");
            }
            else
            {
                RevitConnector.Logging.ConnectorLogger.Info($"UpdateLocalExchange: no matching local exchange found for ExchangeId={exchange?.ExchangeID}");
            }

            // Try to fetch element data model and populate shared ExchangeContext so Revit importer can consume it
            try
            {
                var modelResponse = await this.Client.GetElementDataModelAsync(dataExchangeIdentifier);
                var model = modelResponse.Value;
                if (model?.Elements != null)
                {
                    ExchangeContext.Clear();



                    foreach (var se in model.Elements)
                    {
                        try
                        {
                            // Minimal mapping: Id/Name/Category are commonly present
                            var ed = new SharedModels.ElementData
                            {
                                Id = GetPropString(se, "Id") ?? GetPropString(se, "id") ?? "",
                                Name = GetPropString(se, "Name") ?? GetPropString(se, "name") ?? "",
                                Category = GetPropString(se, "Category") ?? GetPropString(se, "category") ?? "",
                                FamilyType = GetPropString(se, "FamilyType") ?? "",
                                Level = GetPropString(se, "Level") ?? "",
                                MaterialName = GetPropString(se, "MaterialName") ?? "",
                            };

                            // Try numeric bounding fields via reflection
                            TrySetDoubleProp(se, "MinX", v => ed.MinX = v);
                            TrySetDoubleProp(se, "MinY", v => ed.MinY = v);
                            TrySetDoubleProp(se, "MinZ", v => ed.MinZ = v);
                            TrySetDoubleProp(se, "MaxX", v => ed.MaxX = v);
                            TrySetDoubleProp(se, "MaxY", v => ed.MaxY = v);
                            TrySetDoubleProp(se, "MaxZ", v => ed.MaxZ = v);

                            // Numeric metrics
                            TrySetDoubleProp(se, "Length", v => ed.Length = v);
                            TrySetDoubleProp(se, "Area", v => ed.Area = v);
                            TrySetDoubleProp(se, "Volume", v => ed.Volume = v);
                            TrySetDoubleProp(se, "Height", v => ed.Height = v);
                            TrySetDoubleProp(se, "Width", v => ed.Width = v);
                            TrySetDoubleProp(se, "Thickness", v => ed.Thickness = v);
                            TrySetDoubleProp(se, "Sill", v => ed.Sill = v);

                            // Try to extract parameters dictionary if available
                            try
                            {
                                var pprop = se.GetType().GetProperty("Parameters");
                                if (pprop != null)
                                {
                                    var pval = pprop.GetValue(se);
                                    if (pval is System.Collections.IDictionary dict)
                                    {
                                        foreach (var key in dict.Keys)
                                        {
                                            try
                                            {
                                                var sval = dict[key]?.ToString();
                                                if (key != null && sval != null)
                                                    ed.Parameters[key.ToString()] = sval;
                                            }
                                            catch { }
                                        }
                                    }
                                }
                            }
                            catch { }

                            ExchangeContext.Elements.Add(ed);
                        }
                        catch (Exception ex)
                        {
                            RevitConnector.Logging.ConnectorLogger.Error($"UpdateLocalExchange: failed to map element {se?.Id}: {ex.Message}");
                        }
                    }

                    RevitConnector.Logging.ConnectorLogger.Info($"UpdateLocalExchange: populated ExchangeContext with {ExchangeContext.Elements.Count} elements");
                }
            }
            catch (Exception ex)
            {
                RevitConnector.Logging.ConnectorLogger.Error($"UpdateLocalExchange: failed to fetch element model: {ex.Message}");
            }

            // If running inside Revit, attempt to import the exchange elements into the Revit document
            try
            {
                RevitConnector.Logging.ConnectorLogger.Info(
                    "Raising ImportExchange ExternalEvent");

                ExchangeContext.ImportExchangeAction?.Invoke();
            }
            catch (Exception ex)
            {
                RevitConnector.Logging.ConnectorLogger.Error(
                    $"Failed to raise ExternalEvent: {ex}");
            }
        }

        public List<DataExchange> GetLocalExchanges()
        {
            RevitConnector.Logging.ConnectorLogger.Info($"GetLocalExchanges returning {localStorage?.Count ?? 0} items");
            return localStorage?.ToList();
        }

        public void SetLocalExchanges(List<DataExchange> dataExchanges)
        {
            localStorage.Clear();

            ConnectorLogger.Info(
                $"SetLocalExchanges adding {dataExchanges?.Count ?? 0} exchanges");

            localStorage.AddRange(dataExchanges);

            //RevitConnector.Logging.ConnectorLogger.Info($"SetLocalExchanges adding {dataExchanges?.Count ?? 0} exchanges");
            //localStorage.AddRange(dataExchanges);
        }

        public override Task<IEnumerable<string>> UnloadExchangesAsync(
    List<ExchangeItem> exchanges)
        {
            try
            {
                ConnectorLogger.Info(
                    $"UnloadExchangesAsync called for {exchanges?.Count} exchanges");

                if (exchanges == null || exchanges.Count == 0)
                    return Task.FromResult(Enumerable.Empty<string>());

                var unloadedIds = new List<string>();

                foreach (var exchange in exchanges)
                {
                    // Remove from localStorage
                    var existing = localStorage
                        .FirstOrDefault(e => e.ExchangeID == exchange.ExchangeID);

                    if (existing != null)
                    {
                        localStorage.Remove(existing);
                        ConnectorLogger.Info(
                            $"Unloaded exchange: {exchange.ExchangeID}");
                    }

                    unloadedIds.Add(exchange.ExchangeID);
                }

                // Clear elements from ExchangeContext
                ExchangeContext.Elements.Clear();
                ConnectorLogger.Info("ExchangeContext cleared after unload");

                return Task.FromResult<IEnumerable<string>>(unloadedIds);
            }
            catch (Exception ex)
            {
                ConnectorLogger.Error($"UnloadExchangesAsync failed: {ex.Message}");
                return Task.FromResult(Enumerable.Empty<string>());
            }
        }

        public override Task<bool> SelectElementsAsync(List<string> exchangeIds)
        {
            ConnectorLogger.Info(
                $"SelectElementsAsync called with {exchangeIds?.Count} ids");

            return Task.FromResult(true);
        }


        private static IParameter CreateSdkParameter(string name,object value,string group)
        {
            return new Parameter(
                name,
                value?.ToString() ?? "")
            {
                IsCustomParameter = true
            };
        }

        // Reflection helpers used when mapping element model objects returned by SDK
        private static string GetPropString(object obj, string propName)
        {
            try
            {
                var p = obj.GetType().GetProperty(propName);
                if (p == null) return null;
                var v = p.GetValue(obj);
                return v?.ToString();
            }
            catch { return null; }
        }

        private static void TrySetDoubleProp(object obj, string propName, System.Action<double> setter)
        {
            try
            {
                var p = obj.GetType().GetProperty(propName);
                if (p == null) return;
                var val = p.GetValue(obj);
                if (val == null) return;
                if (val is double d)
                {
                    setter(d);
                    return;
                }
                if (double.TryParse(val.ToString(), out double parsed))
                {
                    setter(parsed);
                }
            }
            catch { }
        }
    }
}


































//namespace SampleConnector
//{
//    using Autodesk.DataExchange.BaseModels;
//    using Autodesk.DataExchange.Core;
//    using Autodesk.DataExchange.Core.Enums;
//    using Autodesk.DataExchange.Core.Events;
//    using Autodesk.DataExchange.Core.Models;
//    using Autodesk.DataExchange.DataModels;
//    using Autodesk.DataExchange.Interface;
//    using Autodesk.DataExchange.Models;
//    using Autodesk.DataExchange.ProgressManager.Enums;
//    using Autodesk.DataExchange.UI.Core.Interfaces;
//    using Autodesk.Parameters;

//    using OneOf.Types;
//    using SharedModels;
//    using System;
//    using System.Collections.Generic;
//    using System.Linq;
//    using System.Threading;
//    using System.Threading.Tasks;
//    using System.Windows;
//    using System.Xml.Linq;
//    using SeverityEnum = Autodesk.DataExchange.UI.Core.Enums.Severity;

//    class CustomReadWriteModel : BaseReadWriteExchangeModel
//    {
//        internal IInteropBridge Bridge { get; set; }


//        private string currentRevision;
//        private ElementDataModel currentElementDataModel;
//        private GeometryConfiguration geometryConfiguration;



//        public CustomReadWriteModel(IClient client) : base(client)
//        {
//            AfterCreateExchange += AfterCreateExchangeAction;
//            GetLatestExchangeDetails += GetLatestExchangeDataAsync;
//        }

//        private List<DataExchange> localStorage = new List<DataExchange>();
//        private const int ViewableGenerationDelayMs = 5000;

//        public override async Task<List<DataExchange>> GetExchangesAsync(ExchangeSearchFilter exchangeSearchFilter)
//        {

//            localStorage = await GetValidExchangesAsync(exchangeSearchFilter, localStorage);

//            return localStorage;
//        }

//        public override async Task<DataExchange> GetExchangeAsync(DataExchangeIdentifier dataExchangeIdentifier)
//        {
//            var response = await base.GetExchangeAsync(dataExchangeIdentifier);

//            if (localStorage.Find(item => item.ExchangeID == response.ExchangeID) == null)
//            {
//                response.IsExchangeFromRead = true;
//                localStorage.Add(response);
//            }

//            return response;
//        }


//        public async Task GetLatestExchangeDataAsync(GetLatestExchangeDetailsEventArgs arg)
//        {
//            var exchangeItem = arg.ExchangeItem;

//            var cancellationToken = arg.CancellationToken;
//            var progressManager = this.Client.ProgressStepsManager;
//            var fetchExchangeStep = progressManager.GetProgressStep(ProgressStepId.FetchExchange);
//            fetchExchangeStep.SubSteps = 2;

//            this.Bridge?.SendNotification($"Downloading '{exchangeItem.Name}'", SeverityEnum.Info, 5000);

//            var exchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);

//            try
//            {
//                await this.ProcessExchangeRevisions(exchangeIdentifier, exchangeItem);

//                // Logs Skipped Elements
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId", "Line", "PolyLine");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Unsupported, "elementId", "Line", "FeatureLine");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId", "Line", "CurveSet");

//                await this.DownloadExchangeGeometry(exchangeIdentifier);

//                var successMessage = $"Successfully downloaded '{exchangeItem.Name}'";
//                this.Bridge?.SendNotification(successMessage, SeverityEnum.Success, 0);

//                await this.UpdateLocalExchange(exchangeItem);
//            }
//            catch (Exception e)
//            {
//                var errorMessage = $"Failed to download '{exchangeItem.Name}'";
//                this.Bridge?.SendNotification(errorMessage, SeverityEnum.Error, 0);
//                Console.WriteLine($"{errorMessage}: {e.Message}");
//            }
//        }

//        private async Task DownloadExchangeGeometry(DataExchangeIdentifier exchangeIdentifier)
//        {
//            // Download complete exchange as different formats for demonstration
//            var stepFilePath = this.Client.DownloadCompleteExchangeAsSTEP(exchangeIdentifier);
//            var objFilePath = this.Client.DownloadCompleteExchangeAsOBJ(
//                exchangeIdentifier.ExchangeId,
//                exchangeIdentifier.CollectionId);

//            var downloadExchangeDataStep = this.Client.ProgressStepsManager.GetProgressStep(ProgressStepId.DownloadExchangeData);
//            downloadExchangeDataStep?.MarkAsComplete();

//            Console.WriteLine($"Downloaded geometry: STEP={stepFilePath}, OBJ={objFilePath}");
//        }

//        private async Task ProcessExchangeRevisions(DataExchangeIdentifier exchangeIdentifier, ExchangeItem exchangeItem)
//        {
//            var revResponse = await this.Client.GetExchangeRevisionsAsync(exchangeIdentifier);
//            var revisions = revResponse.Value;
//            var latestRevisionId = revisions.First().Id;
//            var newerRevisions = new List<string>();

//            if (!string.IsNullOrEmpty(this.currentRevision) && this.currentRevision == latestRevisionId)
//            {
//                Console.WriteLine("No changes found");
//                return;
//            }

//            // Update progress for FetchExchange step
//            var fetchExchangeStep = this.Client.ProgressStepsManager.GetProgressStep(ProgressStepId.FetchExchange);
//            fetchExchangeStep?.UpdateProgress();

//            ElementDataModel data = await this.GetOrUpdateElementData(exchangeIdentifier, latestRevisionId, revisions, newerRevisions);
//            fetchExchangeStep?.MarkAsComplete();

//            await this.AnalyzeExchangeElements(data, newerRevisions);
//        }

//        private async Task AnalyzeExchangeElements(ElementDataModel data, List<string> newerRevisions)
//        {
//            // Demonstrate various element analysis operations
//            var wallElements = data.Elements.Where(element => element.Category == "Walls").ToList();
//            var addedElements = data.GetCreatedElements(newerRevisions);
//            var modifiedElements = data.GetModifiedElements(newerRevisions);
//            var deletedElements = data.GetDeletedElements(newerRevisions);

//            // Load geometry for all elements
//            var geometries = await data.GetElementGeometriesAsync(data.Elements);

//            // Log analysis results for sample purposes
//            Console.WriteLine($"Analysis: {wallElements.Count} walls, {addedElements.Count()} added, " +
//                            $"{modifiedElements.Count()} modified, {deletedElements.Count()} deleted elements");
//        }

//        private async Task<ElementDataModel> GetOrUpdateElementData(
//            DataExchangeIdentifier exchangeIdentifier,
//            string latestRevisionId,
//            IEnumerable<ExchangeRevision> revisions,
//            List<string> newerRevisions)
//        {
//            ElementDataModel data;

//            if (this.currentElementDataModel == null)
//            {
//                // Get full exchange data for the first time
//                var response = await this.Client.GetElementDataModelAsync(exchangeIdentifier);
//                this.currentElementDataModel = response.Value;
//                this.currentRevision = latestRevisionId;
//                data = this.currentElementDataModel;
//                newerRevisions.Add(latestRevisionId);
//            }
//            else
//            {
//                // Update with delta changes
//                var response = await this.Client.RetrieveLatestExchangeDataAsync(this.currentElementDataModel);
//                var newRevision = response.Value;

//                if (!string.IsNullOrEmpty(newRevision))
//                {
//                    foreach (var revision in revisions)
//                    {
//                        if (revision.Id == this.currentRevision) break;
//                        newerRevisions.Add(revision.Id);
//                    }
//                    this.currentRevision = newRevision;
//                }

//                data = ElementDataModel.Create(Client);
//            }

//            return data;
//        }


//        public void AfterCreateExchangeAction(object sender, AfterCreateExchangeEventArgs e)
//        {
//            this.localStorage.Add(e.DataExchange);

//            // Trigger viewable generation after exchange is created
//            _ = Task.Run(async () =>
//            {
//                // Wait longer for exchange to fully register on ACC
//                await Task.Delay(8000);

//                for (int attempt = 1; attempt <= 3; attempt++)
//                {
//                    try
//                    {
//#pragma warning disable CS0618
//                        await this.Client.GenerateViewableAsync(
//                            e.DataExchange.ExchangeID,
//                            e.DataExchange.CollectionID);
//#pragma warning restore CS0618
//                        Console.WriteLine($"Viewable generated on attempt {attempt}");
//                        break;
//                    }
//                    catch (Exception retryEx)
//                    {
//                        Console.WriteLine($"Viewable attempt {attempt} failed: {retryEx.Message}");
//                        if (attempt < 3) await Task.Delay(5000);
//                    }
//                }
//            });
//        }

//        public void AfterUpdateExchange(ExchangeDetails exchange)
//        {
//            var dataExchange = localStorage.FirstOrDefault(exchangeItem => exchangeItem.ExchangeID == exchange.ExchangeID);
//            if (dataExchange != null)
//            {
//                dataExchange.Updated = exchange.LastModifiedTime;
//                dataExchange.FileVersionId = exchange.FileVersionUrn;
//            }

//            _sDKOptions.Storage.Add("LocalExchanges", localStorage);
//            _sDKOptions.Storage.Save();
//        }

//        public override List<DataExchange> GetCachedExchanges()
//        {
//            return this.localStorage?.ToList() ?? new List<DataExchange>();
//        }

//        public override async Task UpdateExchangeAsync(ExchangeItem exchangeItem, CancellationToken cancellationToken = default)
//        {
//            try
//            {
//                var dataExchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);
//                var response = await this.Client.GetElementDataModelAsync(dataExchangeIdentifier);

//                // Logs Skipped Elements
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId", "Line", "PolyLine");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Unsupported, "elementId", "Line", "FeatureLine");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId");
//                this._sDKOptions?.Logger?.LogSkippedElement(SkippedElementType.Failed, "elementId", "Line", "CurveSet");

//                this.currentElementDataModel = response.Value;

//                ElementDataModel elementDataModel = await this.PrepareElementDataModel(exchangeItem);

//                await this.Client.SyncExchangeDataAsync(dataExchangeIdentifier, elementDataModel);

//                await this.GenerateViewableAsync(exchangeItem);

//            }
//            catch (Exception e)
//            {
//                this.HandleUpdateError(e, exchangeItem.Name);
//                throw;
//            }
//            finally
//            {
//                // Update exchange details in background
//                _ = Task.Run(async () => await this.UpdateExchangeDetailsAsync(exchangeItem));
//            }
//        }

//        private static DataExchangeIdentifier CreateDataExchangeIdentifier(ExchangeItem exchangeItem)
//        {
//            return new DataExchangeIdentifier
//            {
//                ExchangeId = exchangeItem.ExchangeID,
//                CollectionId = exchangeItem.ContainerID,
//                HubId = exchangeItem.HubId,
//            };
//        }

//        private async Task<ElementDataModel> PrepareElementDataModel(
//    ExchangeItem exchangeItem)
//        {
//            if (this.currentElementDataModel == null)
//            {
//                var edm = await this.CreateInitialExchangeData();

//                return edm;
//            }
//            else
//            {
//                var edm = await this.UpdateExistingExchangeData();

//                return edm;
//            }
//        }

//        [Obsolete]
//        private async Task GenerateViewableAsync(ExchangeItem exchangeItem)
//        {
//            await Task.Run(async () =>
//            {
//                try
//                {
//                    // Simulate processing time - in real scenario this would be determined by the actual process
//                    await Task.Delay(ViewableGenerationDelayMs);
//                    await this.Client.GenerateViewableAsync(exchangeItem.ExchangeID, exchangeItem.ContainerID);
//                }
//                catch (Exception ex)
//                {
//                    this._sDKOptions?.Logger?.Error(ex);
//                    throw;
//                }
//            });
//        }

//        private void HandleUpdateError(Exception exception, string exchangeName)
//        {
//            var errorMessage = $"Failed to update exchange '{exchangeName}': {exception.Message}";
//            // Log the error
//            Console.WriteLine(errorMessage);
//            Console.WriteLine(exception);

//            // For demo purposes, show message box - in production, this should be handled by UI layer
//            System.Windows.MessageBox.Show(exception.Message, "Update Error",
//                System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
//        }

//        private async Task UpdateExchangeDetailsAsync(ExchangeItem exchangeItem)
//        {
//            try
//            {
//                var dataExchangeIdentifier = CreateDataExchangeIdentifier(exchangeItem);
//                var response = await this.Client.GetExchangeDetailsAsync(dataExchangeIdentifier);
//                var exchangeDetails = response.Value;

//                if (exchangeDetails != null)
//                {
//                    exchangeItem.FileVersion = exchangeDetails.FileVersionUrn;
//                    exchangeItem.LastModified = exchangeDetails.LastModifiedTime;
//                    this.AfterUpdateExchange(exchangeDetails);
//                }
//            }
//            catch (Exception ex)
//            {
//                this._sDKOptions?.Logger?.Error($"Failed to update exchange details: {ex.Message}");
//            }
//        }


//        private async Task<ElementDataModel> CreateInitialExchangeData()
//        {
//            var elementDataModel = ElementDataModel.Create(Client);

//            foreach (var wall in ExchangeContext.Elements)
//            {
//                var element = elementDataModel.AddElement(
//                    new ElementProperties(
//                        wall.Id,
//                        wall.Name,
//                        wall.Category,
//                        wall.FamilyType ?? wall.Category,
//                        "Generic Object"));

//                var meshColor = new Autodesk.GeometryUtilities.MeshAPI.Color(
//    wall.ColorR, wall.ColorG, wall.ColorB, 255);

//                var mesh = new Autodesk.GeometryUtilities.MeshAPI.Mesh
//                {
//                    MeshColor = meshColor,
//                    Vertices = new List<Autodesk.GeometryUtilities.MeshAPI.Vertex>(),
//                    Faces = new List<Autodesk.GeometryUtilities.MeshAPI.Face>()
//                };

//                foreach (var v in wall.Geometry.Vertices)
//                    mesh.Vertices.Add(new Autodesk.GeometryUtilities.MeshAPI.Vertex(v[0], v[1], v[2]));

//                for (int fi = 0; fi < wall.Geometry.Faces.Count; fi++)
//                {
//                    var f = wall.Geometry.Faces[fi];
//                    var face = new Autodesk.GeometryUtilities.MeshAPI.Face
//                    {
//                        Corners = new List<int> { f[0], f[1], f[2] }
//                    };

//                    // Apply per-face color if available
//                    if (wall.Geometry.FaceColors != null &&
//                        fi < wall.Geometry.FaceColors.Count)
//                    {
//                        var fc = wall.Geometry.FaceColors[fi];
//                        face.FaceColor = new Autodesk.GeometryUtilities.MeshAPI.Color(
//                            fc[0], fc[1], fc[2], 255);
//                    }

//                    mesh.Faces.Add(face);
//                }

//                if (mesh.Vertices.Count > 0)
//                {
//                    var geom = ElementDataModel.CreateMeshGeometry(mesh, wall.Name);
//                    elementDataModel.SetElementGeometry(element, new List<ElementGeometry> { geom });
//                }

//                await AddRevitParameters(element, wall);
//            }

//            return elementDataModel;
//        }

//        //private async Task<ElementDataModel> CreateInitialExchangeData()
//        //{
//        //    // Create a new ElementDataModel for blank exchange
//        //    var elementDataModel = ElementDataModel.Create(Client);

//        //    // Demonstrate various geometry types with sample data
//        //    await CreateExchangeHelper.AddVariedGeometryObjects(elementDataModel, 3);

//        //    return elementDataModel;
//        //}


//        private async Task<ElementDataModel> UpdateExistingExchangeData()
//        {
//            var elementDataModel = ElementDataModel.Create(Client);

//            foreach (var wall in ExchangeContext.Elements)
//            {
//                var element = elementDataModel.AddElement(
//                    new ElementProperties(
//                        wall.Id,
//                        wall.Name,
//                        wall.Category,
//                        wall.FamilyType ?? wall.Category,
//                        "Generic Object"));

//                var mesh = new Autodesk.GeometryUtilities.MeshAPI.Mesh
//                {
//                    MeshColor = new Autodesk.GeometryUtilities.MeshAPI.Color(
//                        wall.ColorR, wall.ColorG, wall.ColorB, 255),
//                    Vertices = new List<Autodesk.GeometryUtilities.MeshAPI.Vertex>(),
//                    Faces = new List<Autodesk.GeometryUtilities.MeshAPI.Face>()
//                };

//                foreach (var v in wall.Geometry.Vertices)
//                    mesh.Vertices.Add(new Autodesk.GeometryUtilities.MeshAPI.Vertex(
//                        v[0], v[1], v[2]));

//                for (int fi = 0; fi < wall.Geometry.Faces.Count; fi++)
//                {
//                    var f = wall.Geometry.Faces[fi];
//                    var face = new Autodesk.GeometryUtilities.MeshAPI.Face
//                    {
//                        Corners = new List<int> { f[0], f[1], f[2] }
//                    };

//                    if (wall.Geometry.FaceColors != null &&
//                        fi < wall.Geometry.FaceColors.Count)
//                    {
//                        var fc = wall.Geometry.FaceColors[fi];
//                        face.FaceColor = new Autodesk.GeometryUtilities.MeshAPI.Color(
//                            fc[0], fc[1], fc[2], 255);
//                    }

//                    mesh.Faces.Add(face);
//                }

//                if (mesh.Vertices.Count > 0)
//                {
//                    var geom = ElementDataModel.CreateMeshGeometry(mesh, wall.Name);
//                    elementDataModel.SetElementGeometry(
//                        element, new List<ElementGeometry> { geom });
//                }

//                await AddRevitParameters(element, wall);
//            }

//            return elementDataModel;
//        }

//        private async Task AddSampleParametersToNewElements(ElementDataModel elementDataModel)
//        {
//            var newElements = elementDataModel.Elements.Reverse().Take(6).Reverse().ToList();

//            if (newElements.Count > 0) await CreateExchangeHelper.AddUniqueStringParameter(newElements[0]);
//        }

//        private void DeleteSampleElement(ElementDataModel elementDataModel)
//        {
//            var existingElements = elementDataModel.Elements.ToList();
//            if (existingElements.Count > 0)
//            {
//                elementDataModel.DeleteElement(existingElements[0].Id);
//            }
//        }

//        private async Task UpdateLocalExchange(ExchangeItem exchangeItem)
//        {
//            var dataExchangeIdentifier = new DataExchangeIdentifier
//            {
//                CollectionId = exchangeItem.ContainerID,
//                ExchangeId = exchangeItem.ExchangeID,
//                HubId = exchangeItem.HubId,
//            };

//            DataExchange exchange = await base.GetExchangeAsync(dataExchangeIdentifier);
//            if (exchange != null)
//            {
//                exchangeItem.FileVersion = exchange.FileVersionId;
//                exchangeItem.LastModified = exchange.Updated;
//            }

//            var localExchange = localStorage.FirstOrDefault(item => item.ExchangeID == exchange.ExchangeID);
//            if (localExchange != null)
//            {
//                if (localExchange.FileVersionId != exchange.FileVersionId)
//                    localExchange.FileVersionId = exchange.FileVersionId;
//                if (localExchange.Updated != exchange.Updated)
//                    localExchange.Updated = exchange.Updated;
//            }
//        }

//        public List<DataExchange> GetLocalExchanges()
//        {
//            return localStorage?.ToList();
//        }

//        public void SetLocalExchanges(List<DataExchange> dataExchanges)
//        {
//            localStorage.AddRange(dataExchanges);
//        }


//        public override Task<IEnumerable<string>> UnloadExchangesAsync(List<ExchangeItem> exchanges)
//        {
//            return Task.Run(() => exchanges.Select(n => n.ExchangeID));
//        }

//        public override Task<bool> SelectElementsAsync(List<string> exchangeIds)
//        {
//            return Task.FromResult(true);
//        }


//        //    private static async Task AddRevitParameters(
//        //Element element,
//        //ElementData data)
//        //    {
//        //        var parameters = new Dictionary<string, string>
//        //{
//        //    { "Category", data.Category ?? "" },
//        //    { "Family Type", data.FamilyType ?? "" },
//        //    { "Level", data.Level ?? "" },
//        //    { "Length", FormatValue(data.Length) },
//        //    { "Height", FormatValue(data.Height) },
//        //    { "Width", FormatValue(data.Width) },
//        //    { "Thickness", FormatValue(data.Thickness) },
//        //    { "Area", FormatValue(data.Area) },
//        //    { "Volume", FormatValue(data.Volume) },
//        //    { "Sill Height", FormatValue(data.Sill) }
//        //};

//        //        // Add extra Revit parameters but avoid duplicates
//        //        foreach (var kv in data.Parameters)
//        //        {
//        //            if (!parameters.ContainsKey(kv.Key))
//        //            {
//        //                parameters.Add(kv.Key, kv.Value);
//        //            }
//        //        }

//        //        // Create all parameters once
//        //        foreach (var kv in parameters)
//        //        {
//        //            if (string.IsNullOrWhiteSpace(kv.Value))
//        //                continue;

//        //            if (kv.Value == "0.0000")
//        //                continue;

//        //            try
//        //            {
//        //                var param = new Autodesk.DataExchange.DataModels.Parameter(
//        //                    kv.Key,
//        //                    kv.Value);

//        //                await element.CreateInstanceParameterAsync(param);
//        //            }
//        //            catch (Exception ex)
//        //            {
//        //                System.Diagnostics.Debug.WriteLine(
//        //                    $"Parameter Failed: {kv.Key} - {ex.Message}");
//        //            }
//        //        }

//        //        // Material parameter
//        //        if (!string.IsNullOrWhiteSpace(data.MaterialName))
//        //        {
//        //            try
//        //            {
//        //                var materialParam =
//        //                    new Autodesk.DataExchange.DataModels.Parameter(
//        //                        "Material",
//        //                        data.MaterialName);

//        //                await element.CreateInstanceParameterAsync(
//        //                    materialParam);
//        //            }
//        //            catch (Exception ex)
//        //            {
//        //                System.Diagnostics.Debug.WriteLine(
//        //                    $"Material Failed: {ex.Message}");
//        //            }
//        //        }
//        //    }

//        private static bool parameterAdded = false;

//        private static async Task AddRevitParameters(Element element, ElementData data)
//        {
//            var parameters = new Dictionary<string, string>();

//            if (!string.IsNullOrEmpty(data.Category)) parameters["Category"] = data.Category;
//            if (!string.IsNullOrEmpty(data.Level)) parameters["Level"] = data.Level;
//            if (!string.IsNullOrEmpty(data.FamilyType)) parameters["Family Type"] = data.FamilyType;
//            if (data.Height > 0) parameters["Height"] = data.Height.ToString("F4");
//            if (data.Width > 0) parameters["Width"] = data.Width.ToString("F4");
//            if (data.Area > 0) parameters["Area"] = data.Area.ToString("F4");

//            foreach (var kv in parameters)
//            {
//                try
//                {
//                    var param = new Parameter(kv.Key, kv.Value)
//                    {
//                        SampleText = kv.Value,
//                        Description = kv.Key,
//                        ReadOnly = false,
//                        IsCustomParameter = true,
//                        GroupID = Group.IdentityData.DisplayName()
//                    };
//                    await element.CreateInstanceParameterAsync(param);

//                    RevitConnector.Logging.ConnectorLogger.Info(
//                        $"Param OK: {kv.Key} = {kv.Value}");
//                }
//                catch (Exception ex)
//                {
//                    RevitConnector.Logging.ConnectorLogger.Error(
//                        $"Param FAIL: {kv.Key} = {kv.Value} | {ex.Message}");
//                }
//            }
//        }


//        private static string FormatValue(double value)
//        {
//            return value == 0 ? "" : value.ToString("F4");
//        }

//        private static string GetGroupId(string category)
//        {
//            switch (category)
//            {
//                case "Walls":
//                case "Floors":
//                case "Ceilings":
//                case "Roofs":
//                    return Group.Dimensions.DisplayName();
//                case "Doors":
//                case "Windows":
//                    return Group.Dimensions.DisplayName();
//                default:
//                    return Group.IdentityData.DisplayName();
//            }
//        }




//    }



//}

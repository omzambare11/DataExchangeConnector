using Autodesk.DataExchange;
using Autodesk.DataExchange.Core.Enums;
using Autodesk.DataExchange.Core.Interface;
using Autodesk.DataExchange.Core.Models;
using Autodesk.DataExchange.Interface;
using Autodesk.DataExchange.UI.Core;
using Autodesk.DataExchange.UI.Core.Interfaces;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using static System.Net.Mime.MediaTypeNames;
using WindowStateEnum = Autodesk.DataExchange.UI.Core.Enums.WindowState;

namespace SampleConnector
{
    public partial class SampleHostWindow : Window
    {
        private CustomReadWriteModel customReadWriteModel;
        private SDKOptionsDefaultSetup sdkOptions;
        private IClient client;
        private readonly IntPtr _hostHandle;
        public IInteropBridge Bridge { get; private set; }


        public SampleHostWindow()
        {
            //this.InitializeComponent();
            //this.RegisterSystemLanguage();
            this.InitializeConnector();
        }

        public void Destroy()
        {
            if (this.customReadWriteModel != null)
            {
                var exchanges = this.customReadWriteModel.GetLocalExchanges();
                if (exchanges != null)
                {
                    this.sdkOptions?.Storage.Add("LocalExchanges", exchanges);
                }

                this.sdkOptions?.Storage.Save();

                // Destroy interop bridge object and Connector UI
                if (this.customReadWriteModel.Bridge != null)
                {
                    this.customReadWriteModel.Bridge.SetWindowState(WindowStateEnum.Close);
                    InteropBridgeFactory.DestroyAsync(this.customReadWriteModel.Bridge);
                    this.customReadWriteModel.Bridge = null;
                }
            }
        }

        private void RegisterSystemLanguage()
        {
            Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentUICulture = Thread.CurrentThread.CurrentUICulture;

            LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(
                    XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
        }

        private void InitializeConnector()
        {


            // Read configuration
            var authClientId = "vqzxALitdPHMRr507AgLrcAZg1Y8GQfF";
            var authCallback = "http://127.0.0.1:63212/";
            var logLevel = "";
            var connectorName = "Om's Connector";
            var connectorVersion = "1.0.1";
            var hostApplicationName = "Autodesk Revit 2027";
            var hostApplicationVersion = "2027";
            //var authClientId = ConfigurationManager.AppSettings["AuthClientId"];
            //var authClientSecret = ConfigurationManager.AppSettings["AuthClientSecret"];
            //var authCallback = ConfigurationManager.AppSettings["AuthCallback"];
            //var logLevel = ConfigurationManager.AppSettings?["LogLevel"];
            //var connectorName = ConfigurationManager.AppSettings["ConnectorName"];
            //var connectorVersion = ConfigurationManager.AppSettings["ConnectorVersion"];
            //var hostApplicationName = ConfigurationManager.AppSettings["HostApplicationName"];
            //var hostApplicationVersion = ConfigurationManager.AppSettings["HostApplicationVersion"];

            // Validate required configuration
            if (string.IsNullOrEmpty(authClientId))
            {
                throw new ConfigurationErrorsException("AuthClientId is missing from App.config. Please ensure the config file is properly configured.");
            }

            if (string.IsNullOrEmpty(authCallback))
            {
                throw new ConfigurationErrorsException("AuthCallback is missing from App.config. Please ensure the config file is properly configured.");
            }

            if (!authCallback.EndsWith("/"))
            {
                throw new ConfigurationErrorsException("AuthCallback URL must end with a trailing slash '/'. Example: http://127.0.0.1:63212/");
            }

            if (string.IsNullOrEmpty(connectorName) || string.IsNullOrEmpty(connectorVersion) ||
                string.IsNullOrEmpty(hostApplicationName) || string.IsNullOrEmpty(hostApplicationVersion))
            {
                throw new ConfigurationErrorsException("ConnectorName, ConnectorVersion, HostApplicationName, and HostApplicationVersion are required in App.config.");
            }

            // Step 1: SDK Options
            this.sdkOptions = new SDKOptionsDefaultSetup()
            {
                CallBack = authCallback,
                ClientId = authClientId,
                ConnectorName = connectorName,
                ConnectorVersion = connectorVersion,
                HostApplicationName = hostApplicationName,
                HostApplicationVersion = hostApplicationVersion,
            };

            // Step 2: Create Client
            this.client = new Client(this.sdkOptions);

            // Logging
            if (this.GetLogLevel(logLevel) == LogLevel.Debug)
            {
                this.SetDebugLogLevel(this.sdkOptions?.Logger);
            }

            // Step 3: Exchange Model
            this.customReadWriteModel = new CustomReadWriteModel(this.client);

            // Load cached exchanges
            this.LoadLocalExchanges();

            // Step 4: Bridge Options
            var bridgeOptions = InteropBridgeOptions.FromClient(this.client);

            bridgeOptions.Exchange = this.customReadWriteModel;

            bridgeOptions.Invoker =
                new MainThreadInvoker(
                    System.Windows.Threading.Dispatcher.CurrentDispatcher);

            bridgeOptions.FeedbackUrl =
                "https://company-feedback-url";

            // Step 5: Create Bridge
            var bridge = InteropBridgeFactory.Create(bridgeOptions);

            this.customReadWriteModel.Bridge = bridge;
            this.Bridge = bridge;

            // Step 6: Connected Event
            //bridge.ClientStateChanged += (sender, e) =>
            //{
            //    if (e.IsConnected)
            //    {
            //        this.customReadWriteModel.Bridge
            //            .SetDocumentName("Revit Document");
            //    }
            //};

            // Step 7: Launch UI
            _ = InitializeAndLaunchConnectorUi(bridge);
        }

        private async Task InitializeAndLaunchConnectorUi(IInteropBridge interopBridge)
        {
            try
            {
                // Initialize the interop bridge first
                await interopBridge.InitializeAsync();


                // Then launch the connector UI
                await interopBridge.LaunchConnectorUiAsync();
          



            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
                // Log errors during initialization/launching
                this.sdkOptions?.Logger?.Error(ex);
                throw;
            }
        }

        private LogLevel GetLogLevel(string logLevel)
        {
            LogLevel parsedlogLevel;
            bool canConvertToEnum = Enum.TryParse<LogLevel>(logLevel, true, out parsedlogLevel);
            return canConvertToEnum ? parsedlogLevel : LogLevel.Error;
        }

        private void SetDebugLogLevel(ILogger logger)
        {
            logger?.SetDebugLogLevel();
        }

        private void EnableHttpLogsForDebugging()
        {
            (this.client as Client)?.EnableHttpDebugLogging();
        }

        private void LoadLocalExchanges()
        {
            var exchanges = this.sdkOptions.Storage.Get<List<DataExchange>>("LocalExchanges");
            if (exchanges != null)
            {
                this.customReadWriteModel.SetLocalExchanges(exchanges);
            }
        }
    }
}

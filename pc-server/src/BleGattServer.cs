using System;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace WatchControlServer
{
    public class PacketDispatcher
    {
        private readonly IInputInjector _injector;
        private readonly GyroProcessor _gyro;
        private readonly VrMotionHub _vrHub;
        private readonly SequenceDeduplicator _discreteDedup;
        private readonly object _lock = new object();

        public long TotalPackets { get; private set; }
        public long InvalidPackets { get; private set; }
        public string LastEventSummary { get; private set; }
        public DateTime LastPacketUtc { get; private set; }

        public GyroProcessor Gyro { get { return _gyro; } }

        public PacketDispatcher(IInputInjector injector, GyroProcessor gyro)
            : this(injector, gyro, null)
        {
        }

        public PacketDispatcher(IInputInjector injector, GyroProcessor gyro, VrMotionHub vrHub)
        {
            _injector = injector;
            _gyro = gyro;
            _vrHub = vrHub;
            _discreteDedup = new SequenceDeduplicator(250);
            LastEventSummary = "Menunggu koneksi jam...";
            LastPacketUtc = DateTime.MinValue;
        }

        public bool Dispatch(byte[] payload)
        {
            WatchPacket pkt;
            if (!Protocol.TryParse(payload, out pkt))
            {
                lock (_lock)
                {
                    InvalidPackets++;
                }
                return false;
            }

            DateTime nowUtc = DateTime.UtcNow;
            lock (_lock)
            {
                TotalPackets++;
                LastPacketUtc = nowUtc;

                switch (pkt.Opcode)
                {
                    case WatchOpcode.MouseMove:
                        int mdx = (int)Math.Round(pkt.Arg1 * _gyro.Sensitivity);
                        int mdy = (int)Math.Round(pkt.Arg2 * _gyro.Sensitivity);
                        _injector.MoveMouseRelative(mdx, mdy);
                        LastEventSummary = string.Format("TOUCHPAD dx={0}, dy={1}", mdx, mdy);
                        break;

                    case WatchOpcode.MouseButton:
                        if (_discreteDedup.IsDuplicate(pkt.Seq, nowUtc)) return true;
                        MouseButtonId btn = (MouseButtonId)pkt.Byte1;
                        MouseButtonAction act = (MouseButtonAction)pkt.Byte2;
                        _injector.SendMouseButton(btn, act);
                        LastEventSummary = string.Format("BUTTON {0} {1}", btn, act);
                        break;

                    case WatchOpcode.MouseScroll:
                        _injector.SendMouseScroll(pkt.Arg1, pkt.Arg2);
                        LastEventSummary = string.Format("SCROLL v={0}, h={1}", pkt.Arg1, pkt.Arg2);
                        break;

                    case WatchOpcode.PresentCmd:
                        if (_discreteDedup.IsDuplicate(pkt.Seq, nowUtc)) return true;
                        PresentCommand pcmd = (PresentCommand)pkt.Byte1;
                        _injector.SendPresentationCommand(pcmd);
                        LastEventSummary = string.Format("SLIDES {0}", pcmd);
                        break;

                    case WatchOpcode.MediaCmd:
                        if (_discreteDedup.IsDuplicate(pkt.Seq, nowUtc)) return true;
                        MediaCommand mcmd = (MediaCommand)pkt.Byte1;
                        _injector.SendMediaCommand(mcmd);
                        LastEventSummary = string.Format("MEDIA {0}", mcmd);
                        break;

                    case WatchOpcode.GyroDelta:
                        int gdx;
                        int gdy;
                        _gyro.Process(pkt.Arg1, pkt.Arg2, pkt.Byte1, out gdx, out gdy);
                        if (gdx != 0 || gdy != 0)
                        {
                            _injector.MoveMouseRelative(gdx, gdy);
                        }
                        LastEventSummary = (pkt.Byte1 & 0x01) != 0
                            ? "GYRO RECENTER"
                            : string.Format("GYRO yaw={0:F1} pitch={1:F1} -> dx={2}, dy={3}", pkt.Arg1 / 10.0, pkt.Arg2 / 10.0, gdx, gdy);
                        break;

                    case WatchOpcode.Imu6Dof:
                        if (_vrHub != null)
                        {
                            _vrHub.OnImuSample(pkt.Ax, pkt.Ay, pkt.Az, pkt.Gx10, pkt.Gy10, pkt.Gz10, pkt.DtMs, pkt.Byte1, pkt.HasCompass, pkt.Heading10);
                        }
                        LastEventSummary = (pkt.Byte1 & 0x01) != 0
                            ? "VR YAW RESET"
                            : (pkt.HasCompass
                                ? string.Format("VR 9-DoF mag={0:F1} deg", pkt.Heading10 / 10.0)
                                : string.Format("VR IMU a=({0},{1},{2})", pkt.Ax, pkt.Ay, pkt.Az));
                        break;

                    case WatchOpcode.Ping:
                        LastEventSummary = string.Format("PING seq={0} (Watch terhubung!)", pkt.Seq);
                        break;
                }
            }

            return true;
        }
    }

    public class BleGattServer : IDisposable
    {
        private readonly PacketDispatcher _dispatcher;
        private GattServiceProvider _serviceProvider;
        private GattLocalCharacteristic _cmdCharacteristic;
        private GattLocalCharacteristic _statusCharacteristic;
        private bool _disposed;

        public string AdapterMacAddress { get; private set; }
        public string AdvertisementStatus { get; private set; }
        public bool IsAdvertising { get { return AdvertisementStatus == "Started"; } }
        public int ConnectedClients { get; private set; }

        public event Action<string> OnLog;
        public event Action<bool, string> OnAdvertisingChanged;

        public BleGattServer(PacketDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            AdapterMacAddress = "UNKNOWN";
            AdvertisementStatus = "Stopped";
        }

        public async Task<bool> StartAsync()
        {
            BluetoothAdapter adapter = await BluetoothAdapter.GetDefaultAsync().AsTask().ConfigureAwait(false);
            if (adapter == null)
            {
                Log("ERROR: Adaptor Bluetooth tidak ditemukan pada PC ini.");
                return false;
            }

            AdapterMacAddress = Protocol.FormatMacAddress(adapter.BluetoothAddress);

            if (!adapter.IsLowEnergySupported)
            {
                Log("ERROR: Adaptor Bluetooth tidak mendukung BLE (Low Energy).");
                return false;
            }

            if (!adapter.IsPeripheralRoleSupported)
            {
                Log("ERROR: Adaptor Bluetooth tidak mendukung BLE Peripheral Role (GATT Server).");
                return false;
            }

            GattServiceProviderResult providerResult = await GattServiceProvider.CreateAsync(Protocol.ServiceUuid).AsTask().ConfigureAwait(false);
            if (providerResult.Error != BluetoothError.Success)
            {
                Log(string.Format("ERROR: Gagal membuat GattServiceProvider ({0}). Pastikan Bluetooth Windows aktif.", providerResult.Error));
                return false;
            }

            _serviceProvider = providerResult.ServiceProvider;
            _serviceProvider.AdvertisementStatusChanged += OnAdvertisementStatusChanged;

            // 1. Command Characteristic (Write + WriteWithoutResponse, Unpaired Plain access)
            var cmdParams = new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse,
                WriteProtectionLevel = GattProtectionLevel.Plain,
                UserDescription = "WatchControl Command Channel"
            };

            GattLocalCharacteristicResult cmdResult = await _serviceProvider.Service.CreateCharacteristicAsync(
                Protocol.CommandCharUuid, cmdParams).AsTask().ConfigureAwait(false);
            if (cmdResult.Error != BluetoothError.Success)
            {
                Log(string.Format("ERROR: Gagal membuat Command Characteristic ({0}).", cmdResult.Error));
                return false;
            }

            _cmdCharacteristic = cmdResult.Characteristic;
            _cmdCharacteristic.WriteRequested += OnWriteRequested;

            // 2. Status Characteristic (Read + Notify, Unpaired Plain access)
            var statusWriter = new DataWriter();
            statusWriter.WriteString("WC-OK");
            var statusParams = new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Read | GattCharacteristicProperties.Notify,
                ReadProtectionLevel = GattProtectionLevel.Plain,
                StaticValue = statusWriter.DetachBuffer(),
                UserDescription = "WatchControl Status Channel"
            };

            GattLocalCharacteristicResult statusResult = await _serviceProvider.Service.CreateCharacteristicAsync(
                Protocol.StatusCharUuid, statusParams).AsTask().ConfigureAwait(false);
            if (statusResult.Error == BluetoothError.Success)
            {
                _statusCharacteristic = statusResult.Characteristic;
                _statusCharacteristic.SubscribedClientsChanged += OnSubscribedClientsChanged;
            }

            var advParams = new GattServiceProviderAdvertisingParameters
            {
                IsDiscoverable = true,
                IsConnectable = true
            };

            _serviceProvider.StartAdvertising(advParams);
            AdvertisementStatus = _serviceProvider.AdvertisementStatus.ToString();
            Log(string.Format("BLE GATT Server aktif! Status: {0}", AdvertisementStatus));
            NotifyAdvertisingChanged();
            return true;
        }

        private void OnAdvertisementStatusChanged(GattServiceProvider sender, GattServiceProviderAdvertisementStatusChangedEventArgs args)
        {
            AdvertisementStatus = args.Status.ToString();
            Log(string.Format("Status BLE Advertising berubah: {0} (Error: {1})", args.Status, args.Error));
            NotifyAdvertisingChanged();
        }

        private void NotifyAdvertisingChanged()
        {
            Action<bool, string> handler = OnAdvertisingChanged;
            if (handler != null)
            {
                handler(IsAdvertising, AdvertisementStatus);
            }
        }

        private void OnSubscribedClientsChanged(GattLocalCharacteristic sender, object args)
        {
            ConnectedClients = sender.SubscribedClients.Count;
            Log(string.Format("Subscribed BLE clients: {0}", ConnectedClients));
        }

        private async void OnWriteRequested(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
        {
            var deferral = args.GetDeferral();
            try
            {
                GattWriteRequest request = await args.GetRequestAsync().AsTask().ConfigureAwait(false);
                if (request == null)
                {
                    return;
                }

                byte[] payload;
                using (var reader = DataReader.FromBuffer(request.Value))
                {
                    payload = new byte[reader.UnconsumedBufferLength];
                    reader.ReadBytes(payload);
                }

                // Respond ONLY when client requested WriteWithResponse
                if (request.Option == GattWriteOption.WriteWithResponse)
                {
                    request.Respond();
                }

                _dispatcher.Dispatch(payload);
            }
            catch (Exception ex)
            {
                Log("Write error: " + ex.Message);
            }
            finally
            {
                deferral.Complete();
            }
        }

        public void Stop()
        {
            if (_serviceProvider != null)
            {
                try
                {
                    _serviceProvider.StopAdvertising();
                    AdvertisementStatus = "Stopped";
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                Stop();
                _disposed = true;
            }
        }

        private void Log(string message)
        {
            Action<string> handler = OnLog;
            if (handler != null)
            {
                handler(message);
            }
        }
    }
}

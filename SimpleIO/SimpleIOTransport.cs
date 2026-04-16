/*
* MIT License
* 
* Copyright (c) 2026 The DuoWOA authors
* 
* Permission is hereby granted, free of charge, to any person obtaining a copy
* of this software and associated documentation files (the "Software"), to deal
* in the Software without restriction, including without limitation the rights
* to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
* copies of the Software, and to permit persons to whom the Software is
* furnished to do so, subject to the following conditions:
* 
* The above copyright notice and this permission notice shall be included in all
* copies or substantial portions of the Software.
* 
* THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
* IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
* FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
* AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
* LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
* OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
* SOFTWARE.
*/
using MadWizard.WinUSBNet;
using System;
using System.IO;

namespace SimpleIO
{
    public partial class SimpleIOTransport : IDisposable
    {
        private bool Disposed = false;
        private readonly USBDevice USBDevice;
        private readonly USBPipe InputPipe;
        private readonly USBPipe OutputPipe;
        private readonly object UsbLock = new();

        private bool HasCachedV2Results = false;
        private (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) CachedV2Results = (0, new Guid(), false, false, 0, new Guid(), "");

        public SimpleIOTransport(string DevicePath)
        {
            USBDevice = new USBDevice(DevicePath);

            // LineSetState, 1
            // Not sure why this is needed
            byte LineSetState = 34;
            USBDevice.ControlOut(33, LineSetState, 1, 0);

            foreach (USBPipe Pipe in USBDevice.Pipes)
            {
                if (Pipe.IsIn)
                {
                    InputPipe = Pipe;
                }

                if (Pipe.IsOut)
                {
                    OutputPipe = Pipe;
                }
            }

            if (InputPipe == null || OutputPipe == null)
            {
                throw new Exception("Invalid USB device!");
            }
        }

        public byte[]? ExecuteRawMethod(byte[] RawMethod)
        {
            return ExecuteRawMethod(RawMethod, RawMethod.Length);
        }

        public byte[]? ExecuteRawMethod(byte[] RawMethod, int Length)
        {
            byte[] Buffer = new byte[0xF000]; // Should be at least 0x4408 for receiving the GPT packet.
            byte[]? Result = null;
            lock (UsbLock)
            {
                OutputPipe.Write(RawMethod, 0, Length);
                try
                {
                    int OutputLength = InputPipe.Read(Buffer);
                    Result = new byte[OutputLength];
                    System.Buffer.BlockCopy(Buffer, 0, Result, 0, OutputLength);
                }
                catch { } // Reboot command looses connection
            }
            return Result;
        }

        public void ExecuteRawVoidMethod(byte[] RawMethod)
        {
            ExecuteRawVoidMethod(RawMethod, RawMethod.Length);
        }

        public void ExecuteRawVoidMethod(byte[] RawMethod, int Length)
        {
            lock (UsbLock)
            {
                OutputPipe.Write(RawMethod, 0, Length);
            }
        }

        public (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) GetIdV2()
        {
            if (HasCachedV2Results)
            {
                return CachedV2Results;
            }

            int num = 0;

            (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) ID;

            do
            {
                ID = GetId();
                num++;
            }
            while (!ID.supportsFastFlash && !ID.supportsCompatFastFlash && ID.clientVersion < 2 && num < 1000);

            CachedV2Results = ID;
            HasCachedV2Results = true;

            return ID;
        }

        public (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) GetId()
        {
            bool supportsFastFlash = false;
            bool supportsCompatFastFlash = false;
            int clientVersion = 0;

            byte[] buffer = ExecuteRawMethod([(byte)SioOpcode.SioId])!;
            using MemoryStream stream = new(buffer);
            using BinaryReader binaryReader = new(stream);

            long curPosition = binaryReader.ReadInt64();
            byte[] guidBuffer = binaryReader.ReadBytes(16);
            Guid guid = new(guidBuffer);

            if (guidBuffer[0] >= 1)
            {
                supportsFastFlash = true;
            }
            else if (guidBuffer[15] == 1)
            {
                supportsCompatFastFlash = true;
            }

            if (guidBuffer[14] >= 1)
            {
                clientVersion = guidBuffer[14] + 1;
            }

            Guid DeviceUniqueID = new(binaryReader.ReadBytes(16));
            string DeviceFriendlyName = binaryReader.ReadString();

            return (curPosition, guid, supportsFastFlash, supportsCompatFastFlash, clientVersion, DeviceUniqueID, DeviceFriendlyName);
        }

        public bool ContinueBoot()
        {
            byte[] buffer = ExecuteRawMethod([(byte)SioOpcode.SioSkip])!;
            return buffer[0] == 3;
        }

        public void Reboot()
        {
            ExecuteRawVoidMethod([(byte)SioOpcode.SioReboot]);
        }

        public bool EnterMassStorage()
        {
            byte[] buffer = ExecuteRawMethod([(byte)SioOpcode.SioMassStorage])!;
            return buffer[0] == 3;
        }

        public bool QueryForCommandAvailable(SioOpcode Cmd)
        {
            (_, Guid _, bool supportsFastFlash, bool _, int clientVersion, Guid _, string _) = GetIdV2();

            if (clientVersion < 2)
            {
                return Cmd < SioOpcode.SioFastFlash || supportsFastFlash;
            }

            ExecuteRawVoidMethod([(byte)SioOpcode.SioQueryForCmd]);
            byte[] buffer = ExecuteRawMethod([(byte)Cmd])!;
            return buffer[0] != 0;
        }
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~SimpleIOTransport()
        {
            Dispose(false);
        }

        public void Close()
        {
            USBDevice?.Dispose();
        }

        protected virtual void Dispose(bool disposing)
        {
            if (Disposed)
            {
                return;
            }

            if (disposing)
            {
                // Other disposables
            }

            // Clean unmanaged resources here.
            Close();

            Disposed = true;
        }
    }
}
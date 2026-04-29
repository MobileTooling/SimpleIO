using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleIO
{
    public class DeviceSectorBasedReader : SectorBasedReader
    {
        private SimpleIOTransport transport;
        private int transferSize;
        private uint blockSize;
        private ulong lastBlock;

        public DeviceSectorBasedReader(SimpleIOTransport transport)
        {
            this.transport = transport;
            transport.ReadDiskInfo(out transferSize, out blockSize, out lastBlock);
        }

        public ulong GetMaxSectors()
        {
            return lastBlock + 1;
        }

        public ulong GetSectorSize()
        {
            return blockSize;
        }

        public byte[] ReadSectors(ulong FirstSector, ulong LastSector)
        {
            byte[] buffer = new byte[(LastSector - FirstSector + 1) * blockSize];
            transport.ReadDataToBuffer(FirstSector * blockSize, buffer, 0, buffer.Length, transferSize);
            return buffer;
        }

        public bool ReadSectors(ulong FirstSector, ulong LastSector, Stream outputStream)
        {
            outputStream.Write(ReadSectors(FirstSector, LastSector));
            return true;
        }
    }
}

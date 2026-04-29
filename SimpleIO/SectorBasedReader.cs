using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleIO
{
    public interface SectorBasedReader
    {
        public ulong GetSectorSize();

        public ulong GetMaxSectors();

        public byte[] ReadSectors(ulong FirstSector, ulong LastSector);

        public bool ReadSectors(ulong FirstSector, ulong LastSector, Stream outputStream);
    }
}

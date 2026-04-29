using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleIO
{
    public class DeviceStream : Stream
    {
        private SimpleIOTransport transport;
        private int transferSize;
        private uint blockSize;
        private ulong lastBlock;

        public DeviceStream(SimpleIOTransport transport)
        {
            this.transport = transport;
            transport.ReadDiskInfo(out transferSize, out blockSize, out lastBlock);
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => (long)((lastBlock + 1) * blockSize);

        public override long Position
        {
            get => throw new NotImplementedException();
            set => throw new NotImplementedException();
        }

        public override void Flush()
        {
            //throw new NotImplementedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotImplementedException();
            //transport.ReadDataToBuffer(diskOffset, readBuffer, readBufferOffset, readBufferCount, transferSize);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotImplementedException();
        }

        public override void SetLength(long value)
        {
            throw new NotImplementedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotImplementedException();
        }
    }
}

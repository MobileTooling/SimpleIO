using DiscUtils;
using DiscUtils.Containers;
using DiscUtils.Streams;
using SimpleIO;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SioTool.Dump
{
    public class Dump
    {
        private static byte[]? ReadGPTBuffer(SimpleIOTransport transport, uint sectorSize, int MaxPayloadSizeToTargetInBytes)
        {
            // Read 13 sectors, not 6 as usual (128 entries size workaround on lumias)
            byte[] buffer = new byte[sectorSize * 13];
            transport.ReadDataToBuffer(0, buffer, 0, (int)(13 * sectorSize), MaxPayloadSizeToTargetInBytes);
            return buffer;
        }

        private static GPT? ReadGPT(SimpleIOTransport transport, uint sectorSize, int MaxPayloadSizeToTargetInBytes)
        {
            byte[]? GPTLUN = ReadGPTBuffer(transport, sectorSize, MaxPayloadSizeToTargetInBytes);

            if (GPTLUN == null)
            {
                return null;
            }

            using MemoryStream stream = new(GPTLUN);
            return GPT.ReadFromStream(stream, (int)sectorSize);
        }

        private static string ConvertCharArrayToASCIIString(char[] carr)
        {
            return Encoding.ASCII.GetString([.. carr.Select(x => (byte)x)]).Replace("\0", "");
        }

        public static async Task SimpleIODumpStorage(string DevicePath, string VhdxOutputPath)
        {
            Logging.Log("START SimpleIODumpStorage");

            try
            {
                using SimpleIOTransport transport = new(DevicePath);

                Console.WriteLine("Getting Device ID...");

                // Get ID
                (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) = transport.GetIdV2();

                Console.WriteLine("==================");
                Console.WriteLine("Current Position: " + curPosition);
                Console.WriteLine("Guid: " + guid);
                Console.WriteLine("Supports Fast Flash: " + supportsFastFlash);
                Console.WriteLine("Supports Compat Fast Flash: " + supportsCompatFastFlash);
                Console.WriteLine("Client Version: " + clientVersion);
                Console.WriteLine("Device Unique ID: " + DeviceUniqueID);
                Console.WriteLine("Device Friendly Name: " + DeviceFriendlyName);
                Console.WriteLine("==================");

                transport.ReadDiskInfo(out int transferSize, out uint blockSize, out ulong lastBlock);

                Logging.Log();
                Logging.Log($"Transfer Size: {transferSize}");
                Logging.Log($"Total Blocks: {lastBlock + 1}");
                Logging.Log($"Block Size: {blockSize}");
                Logging.Log();

                SetupHelper.SetupContainers();

                long diskCapacity = blockSize * (long)(lastBlock + 1);
                using Stream fs = new FileStream(Path.Combine(VhdxOutputPath, $"eMMC.vhdx"), FileMode.CreateNew, FileAccess.ReadWrite);
                using DiscUtils.Vhdx.Disk outDisk = DiscUtils.Vhdx.Disk.InitializeDynamic(fs, Ownership.None, diskCapacity, Geometry.FromCapacity(diskCapacity, (int)blockSize));

                outDisk.Content.Seek(0, SeekOrigin.Begin);

                Logging.Log("Converting RAW to VHDX");
                transport.ReadDataToStream(0, outDisk.Content, lastBlock * blockSize, transferSize, (int percentage, TimeSpan? remaining) =>
                {
                    Logging.Log(
                        $"{Logging.GetDISMLikeProgressBar((uint)percentage)} {remaining:hh\\:mm\\:ss\\.f}",
                        returnLine: false);
                }, null);
                Logging.Log();
            }
            catch (Exception Ex)
            {
                Logging.Log(Ex.ToString());
            }
            finally
            {
                Logging.Log();
                Logging.Log("END SimpleIODumpStorage");
            }
        }

        public static async Task SimpleIODumpStoragePartitionByUID(string DevicePath, string VhdxOutputPath, Guid Uid)
        {
            Logging.Log("START SimpleIODumpStoragePartitionByUID");

            try
            {
                using SimpleIOTransport transport = new(DevicePath);

                Console.WriteLine("Getting Device ID...");

                // Get ID
                (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) = transport.GetIdV2();

                Console.WriteLine("==================");
                Console.WriteLine("Current Position: " + curPosition);
                Console.WriteLine("Guid: " + guid);
                Console.WriteLine("Supports Fast Flash: " + supportsFastFlash);
                Console.WriteLine("Supports Compat Fast Flash: " + supportsCompatFastFlash);
                Console.WriteLine("Client Version: " + clientVersion);
                Console.WriteLine("Device Unique ID: " + DeviceUniqueID);
                Console.WriteLine("Device Friendly Name: " + DeviceFriendlyName);
                Console.WriteLine("==================");

                transport.ReadDiskInfo(out int transferSize, out uint blockSize, out ulong lastBlock);

                Logging.Log();
                Logging.Log($"Transfer Size: {transferSize}");
                Logging.Log($"Total Blocks: {lastBlock + 1}");
                Logging.Log($"Block Size: {blockSize}");
                Logging.Log();

                bool PartitionFound = false;

                GPT? GPT = null;

                try
                {
                    GPT = ReadGPT(transport, blockSize, transferSize);
                }
                catch (Exception e)
                {
                    Logging.Log(e.ToString());
                }

                if (GPT == null)
                {
                    Logging.Log($"eMMC: No GPT found");
                    return;
                }

                foreach (GPTPartition partition in GPT.Partitions)
                {
                    if (partition.UID == Uid)
                    {
                        if (File.Exists(VhdxOutputPath))
                        {
                            throw new Exception("File already exists");
                        }

                        using FileStream fileStream = File.Create(VhdxOutputPath);

                        SectorBasedReader sectorBasedReader = new DeviceSectorBasedReader(transport);
                        using PartStream partStream = new(sectorBasedReader, partition.FirstLBA, partition.LastLBA);

                        long diskCapacity = partStream.Length;
                        fileStream.SetLength(diskCapacity);


                        StreamPump pump = new()
                        {
                            InputStream = partStream,
                            OutputStream = fileStream,
                            SparseCopy = true,
                            SparseChunkSize = (int)blockSize,
                            BufferSize = (int)(transferSize - (transferSize % blockSize))
                        };

                        long totalBytes = partStream.Length;

                        DateTime now = DateTime.Now;
                        pump.ProgressEvent += (o, e) => { ShowProgress((ulong)e.BytesRead, (ulong)totalBytes, now, false); };

                        Logging.Log("Converting RAW to RAW");
                        pump.Run();
                        Logging.Log();

                        PartitionFound = true;
                        break;
                    }
                }

                if (!PartitionFound)
                {
                    Logging.Log("Partition UID not found.");
                }
            }
            catch (Exception Ex)
            {
                Logging.Log(Ex.ToString());
            }
            finally
            {
                Logging.Log();
                Logging.Log("END SimpleIODumpStoragePartitionByUID");
            }
        }

        public static async Task SimpleIODumpStoragePartitionByName(string DevicePath, string VhdxOutputPath, string Name)
        {
            Logging.Log("START SimpleIODumpStoragePartitionByName");

            try
            {
                using SimpleIOTransport transport = new(DevicePath);

                Console.WriteLine("Getting Device ID...");

                // Get ID
                (long curPosition, Guid guid, bool supportsFastFlash, bool supportsCompatFastFlash, int clientVersion, Guid DeviceUniqueID, string DeviceFriendlyName) = transport.GetIdV2();

                Console.WriteLine("==================");
                Console.WriteLine("Current Position: " + curPosition);
                Console.WriteLine("Guid: " + guid);
                Console.WriteLine("Supports Fast Flash: " + supportsFastFlash);
                Console.WriteLine("Supports Compat Fast Flash: " + supportsCompatFastFlash);
                Console.WriteLine("Client Version: " + clientVersion);
                Console.WriteLine("Device Unique ID: " + DeviceUniqueID);
                Console.WriteLine("Device Friendly Name: " + DeviceFriendlyName);
                Console.WriteLine("==================");

                transport.ReadDiskInfo(out int transferSize, out uint blockSize, out ulong lastBlock);

                Logging.Log();
                Logging.Log($"Transfer Size: {transferSize}");
                Logging.Log($"Total Blocks: {lastBlock + 1}");
                Logging.Log($"Block Size: {blockSize}");
                Logging.Log();

                bool PartitionFound = false;

                GPT? GPT = null;

                try
                {
                    GPT = ReadGPT(transport, blockSize, transferSize);
                }
                catch (Exception e)
                {
                    Logging.Log(e.ToString());
                }

                if (GPT == null)
                {
                    Logging.Log($"eMMC: No GPT found");
                    return;
                }

                foreach (GPTPartition partition in GPT.Partitions)
                {
                    if (ConvertCharArrayToASCIIString(partition.Name) == Name)
                    {
                        if (File.Exists(VhdxOutputPath))
                        {
                            throw new Exception("File already exists");
                        }

                        using FileStream fileStream = File.Create(VhdxOutputPath);

                        SectorBasedReader sectorBasedReader = new DeviceSectorBasedReader(transport);
                        using PartStream partStream = new(sectorBasedReader, partition.FirstLBA, partition.LastLBA);

                        long diskCapacity = partStream.Length;
                        fileStream.SetLength(diskCapacity);

                        StreamPump pump = new()
                        {
                            InputStream = partStream,
                            OutputStream = fileStream,
                            SparseCopy = true,
                            SparseChunkSize = (int)blockSize,
                            BufferSize = (int)(transferSize - (transferSize % blockSize))
                        };

                        long totalBytes = partStream.Length;

                        DateTime now = DateTime.Now;
                        pump.ProgressEvent += (o, e) => { ShowProgress((ulong)e.BytesRead, (ulong)totalBytes, now, false); };

                        Logging.Log("Converting RAW to RAW");
                        pump.Run();
                        Logging.Log();

                        PartitionFound = true;
                        break;
                    }
                }

                if (!PartitionFound)
                {
                    Logging.Log("Partition Name not found.");
                }
            }
            catch (Exception Ex)
            {
                Logging.Log(Ex.ToString());
            }
            finally
            {
                Logging.Log();
                Logging.Log("END SimpleIODumpStoragePartitionByName");
            }
        }

        private static void ShowProgress(ulong readBytes, ulong totalBytes, DateTime startTime, bool Verbose)
        {
            DateTime now = DateTime.Now;
            TimeSpan timeSoFar = now - startTime;

            TimeSpan remaining =
                TimeSpan.FromMilliseconds(timeSoFar.TotalMilliseconds / readBytes * (totalBytes - readBytes));

            double speed = Math.Round(readBytes / 1024L / 1024L / timeSoFar.TotalSeconds);

            Logging.Log(
                $"{Logging.GetDISMLikeProgressBar((uint)(readBytes * 100 / totalBytes))} {speed}MB/s {remaining:hh\\:mm\\:ss\\.f}",
                returnLine: Verbose);
        }
    }
}
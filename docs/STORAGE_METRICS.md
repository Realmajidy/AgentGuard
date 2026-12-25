# Monitoring and storage metrics

On matched SATA HDDs the daemon requests [IOCTL_STORAGE_PREDICT_FAILURE](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntddstor/ni-ntddstor-ioctl_storage_predict_failure) from a zero-access device handle. The 516-byte response carries the Windows prediction flag and a vendor payload. Require a valid revision, distinct attributes and a zero modulo-256 checksum. For WDC WD devices, raw attributes 9, 194, 5, 197, 198 and 199 supply hours, Celsius, reallocations, pending sectors, uncorrectable sectors and interface CRC errors. These raw encodings are vendor-specific. A nonzero cumulative CRC count alone does not establish a current failure. Other vendors get the Windows prediction only if decoding succeeds.

The raw Windows physical disk performance counters are sampled with inventory every five minutes. The dashboard subtracts consecutive byte counters for matching instances, skipping resets. It displays the latest intervals, independently of per-process writes and controller lifetime writes. A restart resets the in-memory history. Manufacturer TBW is unavailable.

When the Windows reliability provider denies access, supported NVMe devices can still supply health data. AgentGuard matches the disk index and model against Windows inventory and sends a [storage property query](https://learn.microsoft.com/en-us/windows/win32/fileio/working-with-nvme-devices) using a handle opened with zero desired access. It also checks this path when only Win32 inventory is available. The [health log](https://learn.microsoft.com/en-us/windows/win32/api/nvme/ns-nvme-nvme_health_info_log) provides temperature, percentage used (which can exceed 100), hours, host data units written (512000 bytes per unit), media errors and critical warning bits. Invalid responses and overflowing counters remain unavailable. Read and write error totals require separate provider counters. SATA SMART may be unavailable even when Windows reports Healthy.

The last sustained-rate alert is retained in the session journal. The dashboard shows recent rate warnings and drive critical warnings on Home.

The daemon samples processes in its Windows session every five seconds. It filters by known executable names and agent-specific directories or a matching PATH executable. Process entries include a parent PID for context. Parent ownership is unverified. Inaccessible candidates are counted separately.

The first successful sample establishes a baseline keyed by PID and creation time. Subsequent samples subtract the previous GetProcessIoCounters transfer counts and divide by monotonic elapsed time. Rates use decimal MB/min. Process Write I/O can include network and other device transfers. Physical disk writes, host writes, NAND writes and remaining lifespan cannot be derived from this data.

The daemon accumulates observed read and write deltas in memory until restart. A missing process, reset counter or changed creation time establishes a fresh baseline. Short-lived processes between samples may be missed. The dashboard lists up to 32 processes by current write rate. Totals include all measured processes.

Each process exceeding 100 MB/min for 10 consecutive seconds produces an in-memory alert. A 300-second cooldown applies per process identity. Gaps longer than twice the sampling interval interrupt sustained detection. The dashboard displays the latest eight alerts. The daemon writes no sample history to disk.

Windows storage inventory runs at startup and every five minutes. MSFT_PhysicalDisk provides model, capacity, media class and health. A unique matching DeviceId from MSFT_StorageReliabilityCounter can provide temperature, wear, hours and error counts. The provider and drive determine what is available. Wear is a vendor-reported indicator. If physical disk inventory fails, Win32_DiskDrive supplies basic inventory when accessible.

Agent path checks also refresh every five minutes. WAL figures are logical file sizes from top-level .db-wal metadata in the Antigravity conversations directory. No database contents are read. The figures indicate usage and carry no cleanup recommendation.

[GetProcessIoCounters](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getprocessiocounters) · [Storage reliability counters](https://learn.microsoft.com/en-us/windows-hardware/drivers/storage/msft-storagereliabilitycounter)

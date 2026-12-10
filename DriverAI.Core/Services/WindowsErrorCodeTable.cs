namespace DriverAI.Core.Services;

public static class WindowsErrorCodeTable
{
    private static readonly IReadOnlyDictionary<int, (string Name, string Description)> Codes =
        new Dictionary<int, (string, string)>
        {
            [0] = ("CM_PROB_NONE", "Device is working properly."),
            [1] = ("CM_PROB_NOT_CONFIGURED", "Device is not configured correctly."),
            [3] = ("CM_PROB_OUT_OF_MEMORY", "The driver for this device might be corrupted, or the system may be running low on memory."),
            [10] = ("CM_PROB_FAILED_START", "This device cannot start."),
            [12] = ("CM_PROB_NORMAL_CONFLICT", "This device cannot find enough free resources to use."),
            [14] = ("CM_PROB_NEED_RESTART", "This device cannot work properly until you restart your computer."),
            [16] = ("CM_PROB_PARTIAL_LOG_CONF", "Windows cannot identify all the resources this device uses."),
            [18] = ("CM_PROB_REINSTALL", "Reinstall the drivers for this device."),
            [19] = ("CM_PROB_REGISTRY", "Windows cannot start this hardware device because its configuration information in the registry is incomplete or damaged."),
            [21] = ("CM_PROB_WILL_BE_REMOVED", "Windows is removing this device."),
            [22] = ("CM_PROB_DISABLED", "This device is disabled."),
            [24] = ("CM_PROB_DEVICE_NOT_THERE", "This device is not present, is not working properly, or does not have all its drivers installed."),
            [28] = ("CM_PROB_FAILED_INSTALL", "The drivers for this device are not installed."),
            [29] = ("CM_PROB_HARDWARE_DISABLED", "This device is disabled because the firmware did not give it the required resources."),
            [31] = ("CM_PROB_FAILED_ADD", "This device is not working properly because Windows cannot load the drivers required for it."),
            [32] = ("CM_PROB_DISABLED_SERVICE", "A driver (service) for this device has been disabled."),
            [33] = ("CM_PROB_TRANSLATION_FAILED", "Windows cannot determine which resources are required for this device."),
            [34] = ("CM_PROB_NO_SOFTCONFIG", "Windows cannot determine the settings for this device."),
            [35] = ("CM_PROB_BIOS_TABLE", "System firmware does not include enough information to properly configure and use this device."),
            [36] = ("CM_PROB_IRQ_TRANSLATION_FAILED", "This device is requesting a PCI interrupt but is configured for an ISA interrupt."),
            [37] = ("CM_PROB_FAILED_DRIVER_ENTRY", "Windows cannot initialize the device driver for this hardware."),
            [38] = ("CM_PROB_DRIVER_FAILED_PRIOR_UNLOAD", "Windows cannot load the device driver because a previous instance of the device driver is still in memory."),
            [39] = ("CM_PROB_DRIVER_FAILED_LOAD", "Windows cannot load the device driver for this hardware. The driver may be corrupted or missing."),
            [40] = ("CM_PROB_DRIVER_SERVICE_KEY_INVALID", "Windows cannot access this hardware because its service key information in the registry is missing or recorded incorrectly."),
            [41] = ("CM_PROB_LEGACY_SERVICE_NO_DEVICES", "Windows successfully loaded the device driver but cannot find the hardware device."),
            [42] = ("CM_PROB_DUPLICATE_DEVICE", "Windows cannot load the device driver because there is a duplicate device already running in the system."),
            [43] = ("CM_PROB_FAILED_POST_START", "Windows has stopped this device because it has reported problems."),
            [44] = ("CM_PROB_HALTED", "An application or service has shut down this hardware device."),
            [45] = ("CM_PROB_PHANTOM", "Currently, this hardware device is not connected to the computer."),
            [46] = ("CM_PROB_SYSTEM_SHUTDOWN", "Windows cannot gain access to this hardware device because the operating system is in the process of shutting down."),
            [47] = ("CM_PROB_HELD_FOR_EJECT", "Windows cannot use this hardware device because it has been prepared for safe removal."),
            [48] = ("CM_PROB_DRIVER_BLOCKED", "The software for this device has been blocked from starting because it is known to have problems with Windows."),
            [49] = ("CM_PROB_REGISTRY_TOO_LARGE", "Windows cannot start new hardware devices because the system hive is too large."),
            [50] = ("CM_PROB_SETPROPERTIES_FAILED", "Windows cannot apply all of the properties for this device."),
            [51] = ("CM_PROB_WAITING_ON_DEPENDENCY", "This device is currently waiting on another device or set of devices to start."),
            [52] = ("CM_PROB_UNSIGNED_DRIVER", "Windows cannot verify the digital signature for the drivers required for this device."),
            [53] = ("CM_PROB_USED_BY_HYPERVISOR", "This device has been reserved for use by the Windows hypervisor."),
            [54] = ("CM_PROB_HIBERNATE_FAILURE", "This device failed to reset during a hibernate cycle."),
            [56] = ("CM_PROB_WAITING_ON_DRIVER", "Windows is still setting up the class configuration for this device."),
            [57] = ("CM_PROB_FAILED_NEEDS_REBOOT", "Windows cannot finish setting up this device until the computer is restarted.")
        };

    public static string Describe(int errorCode)
    {
        if (Codes.TryGetValue(errorCode, out var info))
            return $"Code {errorCode} ({info.Name}): {info.Description}";

        return $"Code {errorCode}: Unknown Windows Device Manager error code.";
    }
}
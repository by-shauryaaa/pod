using System;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

public static class WlanDisconnect
{
    private const uint WLAN_CLIENT_VERSION_VISTA = 2;

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern uint WlanOpenHandle(
        uint dwClientVersion,
        IntPtr pReserved,
        out uint pdwNegotiatedVersion,
        out IntPtr phClientHandle);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern uint WlanCloseHandle(
        IntPtr hClientHandle,
        IntPtr pReserved);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern uint WlanEnumInterfaces(
        IntPtr hClientHandle,
        IntPtr pReserved,
        out IntPtr ppInterfaceList);

    [DllImport("wlanapi.dll", EntryPoint = "WlanDisconnect", SetLastError = true)]
    private static extern uint NativeWlanDisconnect(
        IntPtr hClientHandle,
        ref Guid pInterfaceGuid,
        IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr pMemory);

    [StructLayout(LayoutKind.Sequential)]
    private struct WLAN_INTERFACE_INFO_LIST
    {
        public uint dwNumberOfItems;
        public uint dwIndex;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strInterfaceDescription;
        public int isState;
    }

    private const int wlan_interface_state_connected = 1;

    public static bool DisconnectConnected()
    {
        IntPtr clientHandle = IntPtr.Zero;
        IntPtr ifListPtr = IntPtr.Zero;
        try
        {
            uint error = WlanOpenHandle(WLAN_CLIENT_VERSION_VISTA, IntPtr.Zero, out _, out clientHandle);
            if (error != 0 || clientHandle == IntPtr.Zero) return false;

            error = WlanEnumInterfaces(clientHandle, IntPtr.Zero, out ifListPtr);
            if (error != 0 || ifListPtr == IntPtr.Zero) return false;

            var list = Marshal.PtrToStructure<WLAN_INTERFACE_INFO_LIST>(ifListPtr);
            bool disconnectedAny = false;
            int infoSize = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
            IntPtr current = IntPtr.Add(ifListPtr, Marshal.SizeOf<uint>() * 2);

            for (int i = 0; i < list.dwNumberOfItems; i++)
            {
                var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(current);
                if (info.isState == wlan_interface_state_connected)
                {
                    var guid = info.InterfaceGuid;
                    if (NativeWlanDisconnect(clientHandle, ref guid, IntPtr.Zero) == 0)
                    {
                        disconnectedAny = true;
                    }
                }
                current = IntPtr.Add(current, infoSize);
            }
            return disconnectedAny;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ifListPtr != IntPtr.Zero) WlanFreeMemory(ifListPtr);
            if (clientHandle != IntPtr.Zero) WlanCloseHandle(clientHandle, IntPtr.Zero);
        }
    }
}

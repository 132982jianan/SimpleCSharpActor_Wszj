namespace SimpleRustActor.AOT.Constant
{
    /*
     功能：网络传输、Portal 寻址、心跳周期与混合加密线协议常量总表。
     */
    public static class NetConst
    {
        public const string DefaultPortalUrl = "http://127.0.0.1:20000";
        public const string PortalGamePath = "/game";
        public const string WsProtocolPrefix = "ws://";
        public const string WsPathSuffix = "/ws";

        public const string PortalJsonIpField = "ip";
        public const string PortalJsonPortField = "port";

        public const int HttpTimeoutSeconds = 8;
        public const string HeaderCacheControl = "Cache-Control";
        public const string HeaderNoStore = "no-store";

        public const float HeartbeatIntervalSeconds = 10.0f;

        public const int RsaKeySizeBits = 1024;
        public const int AesKeySizeBits = 128;
        public const int AesBlockSizeBits = 128;
        public const int AesKeyByteLength = 16;
        public const int MaxVarint32Bytes = 5;

        public const int InitialRecvBufferSize = 4096;
        public const int ReceiveChunkSize = 8192;
        public const int MainThreadMaxDrainPerFrame = 64;
    }
}

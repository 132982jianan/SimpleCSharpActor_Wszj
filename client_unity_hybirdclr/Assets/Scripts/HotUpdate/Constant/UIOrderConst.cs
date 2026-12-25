namespace SimpleRustActor.HotUpdate.Constant
{
    /*
     功能：UI 渲染层级基数常量定义，隔离主界面、弹窗、Toast 提示与全局遮罩层级。
     */
    public static class UIOrderConst
    {
        public const int MainBase = 100;
        public const int ModalBase = 1000;
        public const int Toast = 10000;
        public const int Waiting = 20000;
        public const int WaitingBox = 30000;
    }
}

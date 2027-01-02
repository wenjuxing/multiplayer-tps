// 定义客户端启动资源流程对外展示的阶段。
namespace FPSGame.Client
{
    // 启动界面根据阶段显示初始化、检查、下载、完成或失败状态。
    public enum ClientResourceStage
    {
        NotStarted,
        InitializingPackage,
        RequestingVersion,
        LoadingManifest,
        Downloading,
        Ready,
        Failed
    }
}

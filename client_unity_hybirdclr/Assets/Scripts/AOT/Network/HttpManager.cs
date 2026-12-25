using System;
using System.Collections;
using SimpleRustActor.AOT.Constant;
using SimpleRustActor.AOT.Core;
using UnityEngine.Networking;

namespace SimpleRustActor.AOT.Network
{
    /*
     功能：基于 UnityWebRequest 的轻量 HTTP 客户端，负责向 Portal 节点 GET /game 获取可用 Game WebSocket 地址。
     */
    public class HttpManager : MonoSingleton<HttpManager>
    {
        /// <summary>发起异步 HTTP GET 请求并通过回调返回响应文本或错误信息</summary>
        public void Get(string url, Action<string> onSuccess, Action<string> onError)
        {
            // 1. 启动 HTTP GET 请求协程
            StartCoroutine(GetCoroutine(url, onSuccess, onError));
        }

        /// <summary>协程执行 UnityWebRequest GET 请求并按结果分发成功或失败回调</summary>
        private IEnumerator GetCoroutine(string url, Action<string> onSuccess, Action<string> onError)
        {
            // 1. 创建 GET 请求并配置超时与禁用缓存头
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = NetConst.HttpTimeoutSeconds;
                request.SetRequestHeader(NetConst.HeaderCacheControl, NetConst.HeaderNoStore);

                // 2. 等待请求完成并按响应状态触发成功或错误回调
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    onSuccess?.Invoke(request.downloadHandler.text);
                }
                else
                {
                    string err = request.responseCode > 0
                        ? $"请求 Portal 失败: HTTP {request.responseCode} ({request.error})"
                        : $"请求 Portal 失败: {request.error}";
                    onError?.Invoke(err);
                }
            }
        }
    }
}

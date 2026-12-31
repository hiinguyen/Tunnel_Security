using System;
using System.Net;
using System.Net.Http;

namespace Station.Services;

/// <summary>Lời giải thích cho người trực khi backend không nhận thao tác trên cảnh báo.</summary>
internal static class AlertActionErrors
{
    public static string Describe(Exception error) => error is HttpRequestException { StatusCode: HttpStatusCode.Forbidden }
        ? "Tài khoản đang dùng không có quyền xử lý cảnh báo."
        : "Kiểm tra kết nối tới máy chủ rồi thử lại.";
}

using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Mcp;

/// <summary>
/// Tài khoản admin mà MCP server đứng tên khi làm thao tác cần quyền (điều chỉnh lương...).
/// Lấy từ biến môi trường NHATDUC_MCP_ADMIN (username trong bảng Users, Role = Admin).
/// </summary>
public sealed class McpActor
{
    public const string EnvironmentVariable = "NHATDUC_MCP_ADMIN";

    private readonly Lazy<AuthenticatedUser?> _user = new(Load);

    public AuthenticatedUser Require()
    {
        var username = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException(
                $"Chưa cấu hình tài khoản admin cho MCP: đặt biến môi trường {EnvironmentVariable} = username admin.");
        }

        return _user.Value
            ?? throw new InvalidOperationException(
                $"Không tìm thấy tài khoản admin '{username.Trim()}' (biến {EnvironmentVariable}).");
    }

    private static AuthenticatedUser? Load()
    {
        var username = Environment.GetEnvironmentVariable(EnvironmentVariable)?.Trim();
        if (string.IsNullOrEmpty(username))
        {
            return null;
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Username, Role, TeacherId FROM Users WHERE LOWER(Username) = LOWER(@username) LIMIT 1;";
        command.Parameters.AddWithValue("@username", username);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var user = new AuthenticatedUser
        {
            Id = reader.GetInt32(0),
            Username = reader.GetString(1),
            Role = reader.GetString(2),
            TeacherId = reader.IsDBNull(3) ? null : reader.GetInt32(3)
        };

        return string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase) ? user : null;
    }
}

using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CFS.Admin.Application.Abstractions;

namespace CFS.Admin.Infrastructure;

public sealed record PasswordResetOptions
{
    public string ResetUrlBase { get; init; } = "http://localhost:3000/reset-password";
    public int TokenMinutes { get; init; } = 600;
}

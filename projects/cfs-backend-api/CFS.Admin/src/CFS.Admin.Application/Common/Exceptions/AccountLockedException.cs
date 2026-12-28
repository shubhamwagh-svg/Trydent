namespace CFS.Admin.Application.Common;

public sealed class AccountLockedException(string message) : Exception(message);

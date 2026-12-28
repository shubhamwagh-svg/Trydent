using CFS.Integration.Domain.Entities;

namespace CFS.Integration.Application.Abstractions.Security;
public interface IPartnerContextAccessor
{
    IntegrationPartner GetRequiredPartner();
}

#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Orb;

public interface IOrbMasterReferenceData
{
    IReadOnlyList<OrbFieldInfo> GetFields();

    IReadOnlyList<OrbOptionGroup> GetOptionGroups();
}

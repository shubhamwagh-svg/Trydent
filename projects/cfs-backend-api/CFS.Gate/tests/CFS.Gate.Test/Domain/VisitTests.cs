using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;
using Xunit;

namespace CFS.Gate.Test;
public sealed class VisitTests
{
 static Visit NewVisit()=>Visit.Create(Guid.NewGuid(),Guid.NewGuid(),"VISIT-1","MSCU1234567",0.98m,"40","MH12AB1234",0.96m,null,null,DateTimeOffset.UtcNow);
 [Fact] public void StandaloneGateOutSetsArrivalAndDeparture(){var v=NewVisit();var at=DateTimeOffset.UtcNow;v.AddEvent(GateEventType.GateOut,"e2","EDGE-1",at,null,"MSCU1234567",0.9m,"40","MH12AB1234",0.9m,at);Assert.Equal(VisitStatus.Departed,v.Status);Assert.NotNull(v.ArrivedAt);Assert.NotNull(v.DepartedAt);Assert.True(v.DepartedAt >= v.ArrivedAt);}
 [Fact] public void GateOutEarlierThanGateInClampsToArrival(){var v=NewVisit();var at=DateTimeOffset.UtcNow;v.AddEvent(GateEventType.GateIn,"e1","EDGE-1",at,null,"MSCU1234567",0.9m,"40","MH12AB1234",0.9m,at);v.AddEvent(GateEventType.GateOut,"e2","EDGE-1",at.AddMinutes(-5),null,"MSCU1234567",0.9m,"40","MH12AB1234",0.9m,at);Assert.Equal(VisitStatus.Departed,v.Status);Assert.True(v.DepartedAt >= v.ArrivedAt);}
 [Fact] public void GateInThenGateOutCompletesVisit(){var v=NewVisit();var at=DateTimeOffset.UtcNow;v.AddEvent(GateEventType.GateIn,"e1","EDGE-1",at,null,"MSCU1234567",0.9m,"40","MH12AB1234",0.9m,at);v.AddEvent(GateEventType.GateOut,"e2","EDGE-1",at.AddMinutes(5),null,"MSCU1234567",0.9m,"40","MH12AB1234",0.9m,at.AddMinutes(5));Assert.Equal(VisitStatus.Departed,v.Status);Assert.NotNull(v.DepartedAt);}
 [Fact] public void VisitCanTrackTwoContainers(){var v=NewVisit();var now=DateTimeOffset.UtcNow;v.AddContainer("MSCU1234567",0.95m,"20","FRONT",now);v.AddContainer("TGHU7654321",0.93m,"20","REAR",now);Assert.Equal(2,v.Containers.Count);Assert.Contains(v.Containers,x=>x.ContainerNumber=="MSCU1234567");Assert.Contains(v.Containers,x=>x.ContainerNumber=="TGHU7654321");}
 [Fact] public void GateEventCanTrackTwoDetectedContainers(){var v=NewVisit();var at=DateTimeOffset.UtcNow;var e=v.AddEvent(GateEventType.GateIn,"e1","EDGE-1",at,null,"MSCU1234567",0.95m,"20","MH12AB1234",null,at);e.AddContainer("MSCU1234567",0.95m,"20","FRONT",at);e.AddContainer("TGHU7654321",0.93m,"20","REAR",at);Assert.Equal(2,e.Containers.Count);}
}

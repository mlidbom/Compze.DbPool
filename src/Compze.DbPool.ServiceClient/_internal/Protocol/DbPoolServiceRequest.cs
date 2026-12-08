using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>What a client asks of the DbPool service, over a connection of its own (<see cref="DbPoolServiceWire"/>): one of the four<br/>
/// operations a pool asks for (<see cref="RequestOfAPool"/>), or a <see cref="TakeSnapshot"/> of the service's state, which the service's<br/>
/// own <c>status</c> command asks for.</summary>
///<remarks>The message names its operation first, by the name its <see cref="JsonDerivedTypeAttribute"/> gives it: not the class's, so that<br/>
/// renaming a class changes nothing on the wire.</remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Operation")]
[JsonDerivedType(typeof(OpenPool), "OpenPool")]
[JsonDerivedType(typeof(ReserveDatabase), "ReserveDatabase")]
[JsonDerivedType(typeof(ReturnPool), "ReturnPool")]
[JsonDerivedType(typeof(JoinReservation), "JoinReservation")]
[JsonDerivedType(typeof(TakeSnapshot), "TakeSnapshot")]
abstract class DbPoolServiceRequest
{
   ///<summary>The version of the protocol the request is of, <see cref="DbPoolServiceWire.ProtocolVersion"/>: written with each request, so that<br/>
   /// the service, which reads it before the rest of the request, refuses one of another version, saying which it serves.</summary>
   public int ProtocolVersion => DbPoolServiceWire.ProtocolVersion;
}

using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>What a pool asks of the DbPool service, over a connection of its own (<see cref="DbPoolServiceWire"/>): one of four operations on<br/>
/// the pool <see cref="PoolId"/>, at the service's instance of <see cref="Engine"/>. Each may be asked again, as after an answer that was<br/>
/// lost: asking twice has the effect of asking once.</summary>
///<remarks>The message names its operation first, by the name its <see cref="JsonDerivedTypeAttribute"/> gives it: not the class's, so that<br/>
/// renaming a class changes nothing on the wire.</remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Operation")]
[JsonDerivedType(typeof(OpenPool), "OpenPool")]
[JsonDerivedType(typeof(ReserveDatabase), "ReserveDatabase")]
[JsonDerivedType(typeof(ReturnPool), "ReturnPool")]
[JsonDerivedType(typeof(JoinReservation), "JoinReservation")]
abstract class DbPoolServiceRequest
{
   protected DbPoolServiceRequest(SqlEngine engine, Guid poolId)
   {
      Engine = engine;
      PoolId = poolId;
   }

   ///<summary>The version of the protocol the request is of, <see cref="DbPoolServiceWire.ProtocolVersion"/>: written with each request, so that<br/>
   /// the service, which reads it before the rest of the request, refuses one of another version, saying which it serves.</summary>
   public int ProtocolVersion => DbPoolServiceWire.ProtocolVersion;

   public SqlEngine Engine { get; }

   public Guid PoolId { get; }
}

using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring.Core;

namespace Electrode.Wiring.Routing
{
    /// <summary>
    /// Interface for 3D wire routing algorithms.
    /// </summary>
    public interface IWireRouter
    {
        bool ComputeRoute(
            WireData wireData,
            Vector3 startPos,
            Vector3 startNormal,
            Vector3 endPos,
            Vector3 endNormal,
            IReadOnlyList<Bounds> obstacleBounds,
            LaneReservationTable laneTable,
            List<Vector3> outWaypoints);
    }
}

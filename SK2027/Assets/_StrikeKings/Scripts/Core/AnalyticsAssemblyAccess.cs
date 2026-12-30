using System.Runtime.CompilerServices;

// Analytics is a trusted engine-side assembly. Keep the event stream and
// subscription hooks internal rather than exposing raw history publicly.
[assembly: InternalsVisibleTo("StrikeKings.Analytics")]

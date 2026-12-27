using System;

namespace QingChuang
{
    sealed class LocalChannel
    {
        LocalPcm output;
        public Action Failed = delegate
        {
        };
        public bool Exists
        {
            get
            {
                return output != null;
            }
        }

        public void Play(string cue, double volume, bool loop = false, bool pause = false, Action end = null)
        {
            Stop();
            if (Store.Testing || volume <= 0)
                return;
            var current = new LocalPcm();
            output = current;
            try
            {
                current.Play(cue, volume, pause, delegate
                {
                    if (output != current)
                        return;
                    output = null;
                    if (end != null)
                        end();
                });
            }
            catch (Exception e)
            {
                Store.Fault("cue", e);
                Stop();
                Failed();
            }
        }

        public void Stop()
        {
            if (output != null)
            {
                var old = output;
                output = null;
                old.Dispose();
            }
        }
    }
}

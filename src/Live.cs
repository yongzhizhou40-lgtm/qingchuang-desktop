using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace QingChuang
{
    // All UI and cache publication runs on the dispatcher. No operation blocks the window.
    sealed class Live
    {
        public readonly Options O;
        public readonly Ledger Book = new Ledger();
        public readonly RestTimer Rest = new RestTimer();
        public Machine Pc;
        public Therm Sensor;
        public Allowance QuotaData;
        public Forecast Sky;
        public Traffic Net;
        public string Core = "";
        public bool WBusy, QBusy, NBusy, WError, QError, NError, TBusy;
        public bool Closed;
        public int Generation;
        public long NextWeather, NextNet, NextQuota, NextTherm, NextResetTry;
        public long LastWeather, LastNet, LastQuota;
        public Action<string> Update = delegate
        {
        };
        readonly Dispatcher ui;
        int netSync;
        public Live(Options options)
        {
            O = options;
            ui = Dispatcher.CurrentDispatcher;
            Pc = new Machine();
            if (O.WeatherEnabled)
                ReadWeather();
            var q = Store.Read<Allowance>("quota");
            if (q != null && q.Valid())
                QuotaData = q;
            var flow = Store.Read<Traffic>("network");
            if (flow != null && flow.Valid() && flow.Today())
                Net = flow;
            Book.Notify = delegate
            {
                if (!Closed && !ui.HasShutdownStarted)
                    ui.BeginInvoke(new Action(delegate
                    {
                        if (!Closed)
                            Update("history");
                    }), DispatcherPriority.Background);
            };
            if (Store.Testing)
                return;
            Book.Wake(QuotaData, Net);
            Book.Collect(Pc.Ram, -1);
        }

        void ReadWeather()
        {
            Sky = Store.Read<Forecast>(O.City.Key());
            if (Sky != null && !Sky.Valid(O.City))
                Sky = null;
        }

        public void Run<T>(string name, Func<T> fn, Action<T> done)
            where T : class
        {
            Task.Run(delegate
            {
                T value = null;
                try
                {
                    value = fn();
                }
                catch (Exception e)
                {
                    Store.Fault(name, e);
                }

                if (!Closed && !ui.HasShutdownStarted)
                    ui.BeginInvoke(new Action(delegate
                    {
                        if (!Closed)
                        {
                            done(value);
                            Update(name);
                        }
                    }), DispatcherPriority.Background);
            });
        }

        public void Select(City c)
        {
            Generation++;
            O.Choose(c);
            ReadWeather();
            WBusy = WError = false;
            NextWeather = LastWeather = 0;
            Refresh(1);
        }

        public void DisableWeather()
        {
            Generation++;
            Sky = null;
            WBusy = WError = false;
            NextWeather = LastWeather = 0;
        }

        public void Refresh(int section, bool force = true)
        {
            if (Store.Testing)
                return;
            long now = Clock.Stamp();
            if (O.WeatherEnabled && (section == 0 || section == 1) && !WBusy && (now - LastWeather >= 6 || now < LastWeather) && (force || now >= NextWeather || now < LastWeather))
            {
                WBusy = true;
                LastWeather = now;
                int generation = Generation;
                City c = O.City;
                Run("forecast", () => Weather.Get(c), delegate (Forecast f)
                {
                    if (generation != Generation)
                        return;
                    WBusy = false;
                    WError = f == null;
                    if (!WError)
                    {
                        Sky = f;
                        Store.Write(c.Key(), f);
                    }

                    NextWeather = Clock.Stamp() + (WError ? 120 : 1200);
                });
            }

            if ((section == 0 || section == 2) && !QBusy && (now - LastQuota >= 12 || now < LastQuota) && (force || now >= NextQuota || now < LastQuota))
            {
                QBusy = true;
                LastQuota = now;
                Run("quota", Quota.Get, delegate (Allowance a)
                {
                    QBusy = false;
                    QError = a == null;
                    if (!QError)
                    {
                        QuotaData = a;
                        Store.Write("quota", a);
                        Book.Send(() =>
                        {
                            Book.Record(a);
                            Book.Notify();
                        });
                    }

                    NextQuota = Clock.Stamp() + (QError ? 90 : 300);
                });
            }

            if ((section == 0 || section == 3) && !NBusy && (now - LastNet >= 8 || now < LastNet) && (force || now >= NextNet || now < LastNet))
            {
                NBusy = true;
                LastNet = now;
                var copy = Net;
                var all = force || netSync++ % 30 == 0;
                Run("network", () => new Tuple<Traffic, string>(NetworkRead.Get(copy, all), NetworkRead.Running()), delegate (Tuple<Traffic, string> value)
                {
                    NBusy = false;
                    NError = value == null;
                    if (!NError && value.Item1.Today())
                    {
                        var fresh = value.Item1;
                        Core = value.Item2;
                        if (Net == null || !Net.Valid() || !Net.Today() || Net.Days[0].Sum() != fresh.Days[0].Sum() || all)
                            Store.Write("network", fresh);
                        Net = fresh;
                        Book.Send(() =>
                        {
                            Book.Record(fresh);
                            Book.Notify();
                        });
                        Book.Earlier();
                    }

                    NextNet = Clock.Stamp() + (NError ? 90 : 60);
                });
            }

            if ((section == 0 || section == 4) && !TBusy && (force || now >= NextTherm || NextTherm > now + 90))
            {
                TBusy = true;
                Run("thermal", Machine.Temperature, delegate (Therm t)
                {
                    TBusy = false;
                    Sensor = t;
                    NextTherm = Clock.Stamp() + (t == null ? 28 : 6);
                });
            }
        }

        public void Tick()
        {
            Pc.Sample();
            Book.Collect(Pc.Ram, Sensor != null && Sensor.Current() ? Sensor.Celsius : -1);
            if (Net != null && !Net.Today())
            {
                Net = null;
                NextNet = LastNet = 0;
            }

            long now = Clock.Stamp();
            if (Sky != null && Sky.Today() == null && now > LastWeather + 120)
                NextWeather = 0;
            if (QuotaData != null && QuotaData.Slots.Exists(s => s.Expired()) && now >= NextResetTry)
            {
                NextQuota = 0;
                NextResetTry = now + 90;
            }

            Refresh(0, false);
        }
    }
}

using System;
namespace VectorLogistics.Core
{
    public class FixedTickClock
    {
        public int Speed {get;private set;}=1;
        public double BacklogSeconds {get;private set;}
        public double ActiveRealSeconds {get;private set;}
        public double PausedSeconds {get;private set;}
        public void SetSpeed(int speed){if(speed!=0&&speed!=1&&speed!=2&&speed!=4)throw new ArgumentOutOfRangeException(nameof(speed));Speed=speed;}
        public int Advance(double elapsed,Action step)
        {
            if(elapsed<0||double.IsNaN(elapsed)||double.IsInfinity(elapsed))throw new ArgumentOutOfRangeException(nameof(elapsed));
            if(Speed==0){PausedSeconds+=elapsed;return 0;}ActiveRealSeconds+=elapsed;BacklogSeconds+=elapsed*Speed;
            int count=0;while(BacklogSeconds+0.00000001>=0.1&&count<40){step();BacklogSeconds-=0.1;count++;}return count;
        }
        public void ResetDebt(){BacklogSeconds=0;}
        public void ResetSession(double active=0,double paused=0){BacklogSeconds=0;ActiveRealSeconds=active;PausedSeconds=paused;}
    }
}

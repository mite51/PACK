import argparse
from pathlib import Path
from .model import Stats
from .scene import DEFAULT_SCENE

def main():
    parser=argparse.ArgumentParser(description='PACK standalone OvPhysX kart handling lab')
    parser.add_argument('--scene',type=Path,default=DEFAULT_SCENE)
    parser.add_argument('--profile',type=Path)
    sub=parser.add_subparsers(dest='command')
    run=sub.add_parser('test',help='Run repeatable native physics experiments')
    run.add_argument('--scenario',action='append',choices=['launch','brake','steer20','steer40','steer60','release60','slalom','drift','boost','handbrake','reverse'])
    run.add_argument('--no-baseline',action='store_true')
    run.add_argument('--duration',type=float,default=12)
    sub.add_parser('drive',help='Drive and tune with sliders')
    sub.add_parser('calibrate',help='Measure and validate normalized stat endpoints')
    sub.add_parser('acceleration-check',help='Overlay measured acceleration 0, 0.5 and 1 launches')
    sub.add_parser('longitudinal-check',help='Measure extreme acceleration/braking and held-pedal reverse')
    effects=sub.add_parser('effects-check',help='Measure exaggerated boost and handbrake behavior')
    effects.add_argument('--before',type=Path,help='Optional folder with historical boost/handbrake trials')
    oval=sub.add_parser('oval-check',help='Full-throttle oval laps at midpoint and maximum grip (maximum acceleration by default)')
    oval.add_argument('--before',type=Path,help='Optional saved oval-trial JSON to include as a historical comparison')
    args=parser.parse_args()
    stats=Stats.load(args.profile) if args.profile else Stats()
    if args.command=='test':
        from .experiments import run_suite
        if not 1<=args.duration<=180:
            parser.error('duration must be between 1 and 180 seconds')
        run_suite(stats,args.scene,args.scenario,not args.no_baseline,args.duration)
    elif args.command=='acceleration-check':
        from .acceleration_check import compare
        compare(stats,args.scene)
    elif args.command=='calibrate':
        from .calibrate import calibrate
        calibrate(stats,args.scene)
    elif args.command=='longitudinal-check':
        from .longitudinal_check import compare
        compare(stats,args.scene)
    elif args.command=='effects-check':
        from .effects_check import compare
        compare(args.scene,args.before)
    elif args.command=='oval-check':
        from .oval_check import compare
        compare(stats if args.profile else Stats(acceleration=1),args.scene,args.before)
    else:
        from .ui import run
        run(stats,args.scene)

if __name__=='__main__': main()

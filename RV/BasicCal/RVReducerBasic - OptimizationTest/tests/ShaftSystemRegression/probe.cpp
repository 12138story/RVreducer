#include "TANRVReducer.h"
#include <cmath>
extern CRVReducerTAN gRVReducer;
// Verification export only: normal product classes, full two-pass shaft solver.
extern "C" __declspec(dllexport) int ShaftAudit(double angle, int oldRadial, int manual, double seed, double* out) {
 auto& g=gRVReducer.mFirstGearPair;
 const double saved=g.mGear.F_r;
 if(oldRadial) g.mGear.F_r=g.mGear.F_t*g.alpha_n/std::cos(g.beta);
 g.CalForceVectorByRotAng(angle);
 g.mGear.F_r=saved;
 if(manual) { double v[6]={1200,-2300,400,5000,-6000,7000}; for(int j=0;j<6;j++)g.mGear.ShaftForceVector[j]=v[j]; }
 auto& gear=g.mGear; double loc[2]={70,0}; gear.DefineLocationPara(loc);
 CBearingTAN b[2];
 for(int i=0;i<2;i++) { b[i].DefineTaperedRollerBearing(360,500000,600000,.3,1.7,1.0); double pos[6]={0,20.0+100*i,0,0,i==0?1.0:-1.0,20}; b[i].DefineLocationPara(pos); }
 CShaftSystemTAN s; s.mSupplementBCNodeZCoor=seed;
 s.mBCNodeList.reserve(3);
 s.PushBackInvGear(&gear); for(int i=0;i<2;i++)s.PushBackBearing(&b[i]);
 double z[9]={0,10,20,40,60,80,100,120,140},dir[3]={0,0,1},r[8]={50,50,50,50,50,50,50,50}; int sec[8]={1,1,1,1,1,1,1,1};
 s.mShaft.DefineOrginGeometry(9,z,dir,sec,r);s.mShaft.mEX=2.1e8;s.mShaft.mPRXY=.3;
 s.CalShaftSystem();
 int k=0;out[k++]=s.mSupplementBCNodeZCoor;for(int j=0;j<6;j++)out[k++]=gear.ShaftForceVector[j];
 for(int i=0;i<2;i++){out[k++]=b[i].Fr;out[k++]=b[i].Fa_ex;}
 out[k++]=s.mShaft.mNodeZCoorList.size();
 int i=0; for(double x:s.mShaft.mNodeZCoorList){out[k++]=x; for(int j=0;j<6;j++)out[k++]=s.mShaft.mSolver.TotalFValue[6*i+j];for(int j=0;j<6;j++)out[k++]=s.mShaft.mSolver.TotalUValue[6*i+j];i++;}
 for(int j=0;j<2;j++) {int idx=0; for(double x:s.mShaft.mNodeZCoorList) { if(x==20.0+100*j)break;idx++;} auto& f=s.mShaft.mSolver.TotalFValue;double fr=std::hypot(f[6*idx],f[6*idx+1])/1000;double fa=std::abs(f[6*idx+2])/1000;b[j].BearingBasicLifeL10(fa,fr);out[k++]=b[j].P;out[k++]=b[j].L10; }
 return k;
}

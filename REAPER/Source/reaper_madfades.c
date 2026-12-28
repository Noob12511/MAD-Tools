// Native REAPER extension, Win64. See reaper-sdk/sdk/reaper_plugin.h.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <stdbool.h>
#include <math.h>
#include <stdlib.h>
typedef struct {int version; HWND main; int (*reg)(const char*,void*); void *(*get)(const char*);} Host;
typedef struct {ACCEL key;const char* name;} Action;
#define API(X) \
 X(void*,EnumProjects,(int,char*,int)) \
 X(int,CountSelectedMediaItems,(void*)) \
 X(void*,GetSelectedMediaItem,(void*,int)) \
 X(void*,GetItemFromPoint,(int,int,bool,void**)) \
 X(bool,IsMediaItemSelected,(void*)) \
 X(void*,GetActiveTake,(void*)) \
 X(void*,GetMediaItemTrack,(void*)) \
 X(double,GetMediaTrackInfo_Value,(void*,const char*)) \
 X(bool,TakeIsMIDI,(void*)) \
 X(bool,ValidatePtr2,(void*,void*,const char*)) \
 X(void,SetMediaItemSelected,(void*,bool)) \
 X(double,GetMediaItemInfo_Value,(void*,const char*)) \
 X(bool,SetMediaItemInfo_Value,(void*,const char*,double)) \
 X(void,Undo_BeginBlock2,(void*)) \
 X(void,Undo_EndBlock2,(void*,const char*,int)) \
 X(void,UpdateArrange,(void)) \
 X(void,PreventUIRefresh,(int))
#define DECL(type,name,args) static type (*name)args;
API(DECL)
static int (*reg)(const char*,void*);
static Action odd={{FVIRTKEY|FCONTROL|FALT,'I',0},"MAD: 隔选物件（保留第 1、3、5… 个）"};
static Action both={{FVIRTKEY|FCONTROL|FALT|FSHIFT,'F',0},"MAD: 将鼠标下所选物件的淡入淡出复制给选区"};
typedef struct {void* item; double pos,len,fade[2],automatic[2],shape[2],dir[2],track; int ordinal;} Row;
static Row *rows;
static int capacity,n,anchor,busy;
static void *project;
static const char *lengths[]={"D_FADEINLEN","D_FADEOUTLEN"};
static const char *autos[]={"D_FADEINLEN_AUTO","D_FADEOUTLEN_AUTO"};
static const char *shapes[]={"C_FADEINSHAPE","C_FADEOUTSHAPE"};
static const char *dirs[]={"D_FADEINDIR","D_FADEOUTDIR"};
#define val GetMediaItemInfo_Value
#define set SetMediaItemInfo_Value
static int locked(void *i){return (int)val(i,"C_LOCK")&1;}
static int audio(void *i){void *t=GetActiveTake(i);return t && !TakeIsMIDI(t);}
static void get(Row *r,void *i){
 r->item=i;r->pos=val(i,"D_POSITION");r->len=val(i,"D_LENGTH");
 for(int k=0;k<2;k++){
  r->fade[k]=val(i,lengths[k]);r->automatic[k]=val(i,autos[k]);
  r->shape[k]=val(i,shapes[k]);r->dir[k]=val(i,dirs[k]);
 }
}
static void reset(void){n=0;anchor=-1;project=NULL;}
static void capture(void *p,void *lead,int any){
 reset();int count=CountSelectedMediaItems(p);
 if(count<2 || count>100000)return;
 if(count>capacity){
  Row *next=realloc(rows,sizeof(Row)*count);
  if(!next)return;
  rows=next;capacity=count;
 }
 project=p;
 for(int k=0;k<count;k++){
  void *i=GetSelectedMediaItem(p,k);
  if(!i || locked(i) || (!any && !audio(i)))continue;
  get(rows+n,i);rows[n].ordinal=k;
  if(any)rows[n].track=GetMediaTrackInfo_Value(GetMediaItemTrack(i),"IP_TRACKNUMBER");
  if(i==lead)anchor=n;
  n++;
 }
 if(n<2 || (lead && anchor<0))reset();
}
static int differs(double a,double b){return fabs(a-b)>.00000001;}
static int valid(void *i){return ValidatePtr2(project,i,"MediaItem*") && !locked(i);}
// Explicit command only. Leave dragging and mouse modifiers entirely to REAPER.
static void copy_fades(void){
 if(n<2 || anchor<0 || project!=EnumProjects(-1,NULL,0))return;
 const Row src=rows[anchor];
 if(!valid(src.item) || !IsMediaItemSelected(src.item))return;
 int started=0;
 for(int j=0;j<n;j++){
  if(j==anchor || !valid(rows[j].item))continue;
  void *i=rows[j].item;
  const Row dest=rows[j];
  int change[2];
  for(int k=0;k<2;k++)
   change[k]=src.automatic[k]<=0 && dest.automatic[k]<=0;
  for(int k=0;k<2;k++){
   if(!change[k])continue;
   double limit=dest.len-(change[1-k]?0:fmax(dest.automatic[1-k],dest.fade[1-k]));
   double size=fmin(src.fade[k],fmax(0,limit));
   if(change[0] && change[1] && src.fade[0]+src.fade[1]>dest.len)
     size=dest.len*src.fade[k]/(src.fade[0]+src.fade[1]);
   int setCurve=(src.shape[k]!=dest.shape[k] || differs(src.dir[k],dest.dir[k]));
   if(!differs(size,dest.fade[k]) && !setCurve)continue;
   if(!started){Undo_BeginBlock2(project);PreventUIRefresh(1);started=1;}
   if(differs(size,dest.fade[k]))set(i,lengths[k],size);
   if(setCurve){set(i,shapes[k],src.shape[k]);set(i,dirs[k],src.dir[k]);}
  }
 }
 if(started){
  PreventUIRefresh(-1);UpdateArrange();
  Undo_EndBlock2(project,"MAD 复制淡入淡出",-1);
 }
}
static void *under(void){
 POINT pt;if(!GetCursorPos(&pt))return NULL;
 DWORD pid;GetWindowThreadProcessId(WindowFromPoint(pt),&pid);
 return pid==GetCurrentProcessId()?GetItemFromPoint(pt.x,pt.y,false,NULL):NULL;
}
static int order(const void *x,const void *y){
 const Row *a=x,*b=y;
 if(a->pos!=b->pos)return a->pos<b->pos?-1:1;
 if(a->track!=b->track)return a->track<b->track?-1:1;
 return a->ordinal-b->ordinal;
}
static bool run(int id,int flag){
 (void)flag;
 if(busy || (id!=odd.key.cmd && id!=both.key.cmd))return false;
 void *p=EnumProjects(-1,NULL,0);if(!p)return false;
 busy=1;reset();
 if(id==odd.key.cmd){
  capture(p,NULL,1);
  if(n>1){
   qsort(rows,n,sizeof(Row),order);Undo_BeginBlock2(p);
   for(int k=1;k<n;k+=2)SetMediaItemSelected(rows[k].item,false);
   UpdateArrange();Undo_EndBlock2(p,"MAD 隔选物件",-1);
  }
 }else{
  void *i=under();if(i && IsMediaItemSelected(i)){capture(p,i,0);copy_fades();}
 }
 reset();busy=0;return true;
}
static void action(Action *a,char *id){
 a->key.cmd=(WORD)reg("command_id",id);if(a->key.cmd)reg("gaccel",a);
}
__declspec(dllexport) int ReaperPluginEntry(HINSTANCE mod,Host *h){
 (void)mod;
 if(!h){
  if(reg){reg("-hookcommand",run);
    reg("-gaccel",&odd);reg("-gaccel",&both);}
  free(rows);rows=NULL;return 0;
 }
 if(h->version!=0x20e || !h->get || !h->reg)return 0;
 #define LOAD(type,name,args) if(!(name=h->get(#name)))return 0;
 API(LOAD)
 reg=h->reg;
 action(&odd,"MAD_ALTERNATE_ITEMS");action(&both,"MAD_COPY_FADES");
 reg("hookcommand",run);return 1;
}

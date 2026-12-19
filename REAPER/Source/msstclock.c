// MSST / REAPER x64. Only modifies the captions of two labels in Item Properties.
// Entry point ABI: https://github.com/justinfrankel/reaper-sdk/blob/main/sdk/reaper_plugin.h
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <wchar.h>
#include <math.h>
#include <stdbool.h>
#include <string.h>
#include <stdlib.h>
#include <locale.h>

typedef struct {
 int version;
 HWND main;
 int (*reg)(const char*,void*);
 void *(*get)(const char*);
} Host;
#define API(X) \
 X(int,CountSelectedMediaItems,(void*)) \
 X(void*,GetSelectedMediaItem,(void*,int)) \
 X(void*,GetActiveTake,(void*)) \
 X(void*,GetMediaItemTake_Source,(void*)) \
 X(void,GetMediaSourceFileName,(void*,char*,int)) \
 X(double,GetMediaItemInfo_Value,(void*,const char*)) \
 X(double,GetMediaItemTakeInfo_Value,(void*,const char*)) \
 X(int,GetTakeNumStretchMarkers,(void*)) \
 X(int,GetTakeStretchMarker,(void*,int,double*,double*)) \
 X(double,GetTakeStretchMarkerSlope,(void*,int)) \
 X(bool,GetSetMediaItemTakeInfo_String,(void*,const char*,char*,bool)) \
 X(const char*,GetTakeName,(void*))
#define DECL(type,name,args) static type (*name)args;
API(DECL)
static int (*reg)(const char*,void*);
static HWND mainwnd,prop,group,desc;
static wchar_t group0[256],desc0[256],last[512];
static ULONGLONG next;
static int busy;
static char file[32768],tag[32768],cached[32768];
static double base,span;
static ULONGLONG retry;
static _locale_t cloc;

static bool read_job(const char *path) {
 if(!path || !path[0] || path[1]!=':' || path[2]!='\\')return false;
 const char *name=strrchr(path,'\\');
 if(!name || (_stricmp(name,"\\result.mov") && _stricmp(name,"\\result.wav")))return false;
 if(name-path<48 || _strnicmp(name-48,"\\MSST Takes\\",12))return false;
 if(!strcmp(cached,path) && GetTickCount64()<retry)return true;
 wchar_t request[32768];
 int n=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,path,(int)(name-path)+1,request,32750);
 if(n<=0)return false;
 wcscpy(request+n,L"request");
 FILE *f=_wfopen(request,L"rb");
 if(!f)return false;
 char line[4096],first[128],length[128];
 bool ok=fgets(line,sizeof line,f) && strchr(line,'\n') && fgets(first,sizeof first,f) && fgets(length,sizeof length,f);
 fclose(f);
 if(!ok)return false;
 char *e;
 double b=_strtod_l(first,&e,cloc);
 if(e==first || (*e!='\r' && *e!='\n') || !(b>=0 && b<36000000))return false;
 double len=_strtod_l(length,&e,cloc);
 if(!(len>0 && len<36000000))return false;
 strcpy(cached,path);base=b;span=len;retry=GetTickCount64()+5000;
 return true;
}
static double mapped(void *t,double x) {
 int count=GetTakeNumStretchMarkers(t);
 if(count<=0)return GetMediaItemTakeInfo_Value(t,"D_STARTOFFS")+x;
 double a,b,c,d;
 if(GetTakeStretchMarker(t,0,&a,&b)<0)return NAN;
 if(x<=a)return b+x-a;
 // The markers are in take time, and their source coordinates are absolute.
 int lo=0,hi=count;
 while(hi-lo>1){
  int m=(lo+hi)/2;
  if(GetTakeStretchMarker(t,m,&c,&d)<0)return NAN;
  if(c<x){lo=m;a=c;b=d;}else hi=m;
 }
 if(hi==count)return b+x-a;
 if(GetTakeStretchMarker(t,hi,&c,&d)<0 || c<=a)return NAN;
 double u=(x-a)/(c-a);
 return b+(d-b)*u*(1+GetTakeStretchMarkerSlope(t,lo)*(u-1));
}
static void stamp(wchar_t *s,double value){
 int64_t m=(int64_t)(value*1000+.5);
 swprintf(s,32,L"%02d:%02d:%02d.%03d",(int)(m/3600000),(int)(m/60000%60),(int)(m/1000%60),(int)(m%1000));
}
static void restore(void) {
 if(IsWindow(group) && GetParent(group)==prop && GetDlgItem(prop,1656)==group){
  wchar_t buf[512];GetWindowTextW(group,buf,512);
  if(!wcscmp(buf,last))SetWindowTextW(group,group0);
  if(GetDlgItem(prop,1240)==desc){
   GetWindowTextW(desc,buf,512);
   if(!wcscmp(buf,L"分离文件偏移:"))SetWindowTextW(desc,desc0);
  }
 }
 group=desc=prop=NULL;last[0]=0;
}
static BOOL CALLBACK find_dialog(HWND w,LPARAM out){
 if(!IsWindowVisible(w) || !GetDlgItem(w,1656) || !GetDlgItem(w,1012) || !GetDlgItem(w,1240) ||
    !GetDlgItem(w,1037) || !GetDlgItem(w,1151) || !GetDlgItem(w,1014))return TRUE;
 wchar_t cls[64];
 GetClassNameW(GetDlgItem(w,1012),cls,64);
 if(_wcsicmp(cls,L"Edit"))return TRUE;
 *(HWND*)out=w;return FALSE;
}
static void update(void){
 HWND h=NULL;
 if(IsWindowVisible(prop))find_dialog(prop,(LPARAM)&h);
 if(!h)EnumThreadWindows(GetWindowThreadProcessId(mainwnd,NULL),find_dialog,(LPARAM)&h);
 if(!h || CountSelectedMediaItems(NULL)!=1){restore();return;}
 void *item=GetSelectedMediaItem(NULL,0);
 void *take=item?GetActiveTake(item):NULL;
 void *src=take?GetMediaItemTake_Source(take):NULL;
 if(!src){restore();return;}
 // Never show one selection's mapping over another item's properties.
 const char *tn=GetTakeName(take);
 wchar_t shown[2048]={0},actual[2048]={0};
 GetDlgItemTextW(h,1037,shown,2048);
 if(!tn || !MultiByteToWideChar(CP_UTF8,0,tn,-1,actual,2048) || wcscmp(shown,actual)){restore();return;}
 file[0]=0;
 GetMediaSourceFileName(src,file,sizeof file);
 const char *fn=strrchr(file,'\\');
 if(!fn || (_stricmp(fn,"\\result.mov") && _stricmp(fn,"\\result.wav"))){restore();return;}
 if(!read_job(file)){
  tag[0]=0;
  if(!GetSetMediaItemTakeInfo_String(take,"P_EXT:MSST_LINK",tag,false) ||
    !strrchr(tag,'\\') || _stricmp(strrchr(tag,'\\'),fn) || !read_job(tag)){restore();return;}
 }
 double a=mapped(take,0);
 double b=mapped(take,GetMediaItemInfo_Value(item,"D_LENGTH")*GetMediaItemTakeInfo_Value(take,"D_PLAYRATE"));
 if(!isfinite(a)||!isfinite(b)){restore();return;}
 if(h!=prop || group!=GetDlgItem(h,1656) || desc!=GetDlgItem(h,1240)){
  restore();prop=h;group=GetDlgItem(h,1656);desc=GetDlgItem(h,1240);
  GetWindowTextW(group,group0,256);GetWindowTextW(desc,desc0,256);
 }
 wchar_t text[512],start[32],end[32],buf[512];
 if(a<-.0005 || a>=span+.0005 || b<a || (b>span+.001 && GetMediaItemInfo_Value(item,"B_LOOPSRC")!=0)){
  swprintf(text,512,L"%ls    |    原片范围超界或循环",group0);
 }else{
  stamp(start,base+fmax(0,a));stamp(end,base+fmin(b,span));
  swprintf(text,512,L"%ls    |    原片起点  %ls     终点  %ls%ls",group0,start,end,b>span+.001?L"（至源尾）":L"");
 }
 GetWindowTextW(group,buf,512);
 if(wcscmp(buf,text)){
  wcscpy(last,text);
  SetWindowTextW(group,text);
  InvalidateRect(h,NULL,TRUE);
 }
 GetWindowTextW(desc,buf,512);
 if(wcscmp(buf,L"分离文件偏移:"))SetWindowTextW(desc,L"分离文件偏移:");
}
static void tick(void){
 ULONGLONG now=GetTickCount64();
 if(busy || now<next)return;
 next=now+150;busy=1;update();busy=0;
}
__declspec(dllexport) int ReaperPluginEntry(HINSTANCE module,Host *h){
 (void)module;
 if(!h){
  if(reg)reg("-timer",tick);
  restore();
  if(cloc)_free_locale(cloc);
  return 0;
 }
 if(h->version!=0x20e || !h->get || !h->reg)return 0;
 #define LOAD(type,name,args) if(!(name=h->get(#name)))return 0;
 API(LOAD)
 cloc=_create_locale(LC_NUMERIC,"C");
 if(!cloc)return 0;
 mainwnd=h->main;reg=h->reg;
 if(!reg("timer",tick)){_free_locale(cloc);cloc=NULL;return 0;}
 return 1;
}

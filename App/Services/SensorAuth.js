async origin => {
  if (location.origin!==origin || !/^https:\/\/(?:a\.)?discord-sensor\.com$/.test(origin))return "unknown";
  try{
    const response=await fetch(origin+"/api/get-user-data",{credentials:"include",cache:"no-store",signal:AbortSignal.timeout(10000)});
    if(response.status===401)return "login";
    const type=response.headers.get("content-type")||"";
    if(!type.includes("application/json"))return response.status===403?"challenge":"unknown";
    const data=await response.json();
    if(response.ok && /^\d{15,20}$/.test(String(data.id)))return "session";
    if(response.ok && data.id==null)return "login";
    return response.status===403?"login":"unknown";
  }catch{return "unknown";}
}

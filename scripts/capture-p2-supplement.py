"""Task 10 supplemental read/metadata discovery on the same isolated pinned oracle."""
import importlib.util
import json
import os
from hashlib import sha256
from pathlib import Path
from urllib.parse import urljoin, urlsplit, parse_qsl

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location("capture",ROOT/"scripts/capture-p2-catalog.py")
p2=importlib.util.module_from_spec(spec)
spec.loader.exec_module(p2)

FAMILIES={
    "cat":("/api/part/category/","category",("parent","name","structural","default_keywords","icon","default_location")),
    "part":("/api/part/","part",("category","name","IPN","revision","revision_of","variant_of","initial_stock","initial_supplier","duplicate","copy_category_parameters")),
    "template":("/api/parameter/template/","template",("name","model_type","units","choices","checkbox","unique","selectionlist")),
    "category-param":("/api/part/category/parameters/","category_param",("category","template","default_value")),
    "param":("/api/parameter/","param",("model_type","model_id","template","data","data_numeric")),
    "company":("/api/company/","company",("name","currency","is_supplier","is_manufacturer","is_customer","is_internal","active")),
    "manufacturer":("/api/company/part/manufacturer/","manufacturer",("part","manufacturer","MPN")),
    "supplier":("/api/company/part/","supplier",("part","supplier","manufacturer_part","SKU","pack_quantity","pack_quantity_native","primary")),
    "attachment":("/api/attachment/","attachment",("attachment","model_type","model_id","filename","file_size","comment","link")),
}
TYPES={"field","related field","dependent field","json","boolean","integer","float","number","decimal","string","email","url","choice","multiple choice","list","nested object","date","datetime","time","file upload","image upload","hidden"}
MODELS={"part","partcategory","company","manufacturerpart","supplierpart","parametertemplate","parameter","stocklocation","user","owner","contenttype","selectionlist","group","part.part","part.partcategory","company.company","company.manufacturerpart","company.supplierpart"}
API_PATHS={item[0] for item in FAMILIES.values()}|{"/api/contenttype/","/api/stock/location/","/api/user/","/api/selection/","/api/user/owner/"}
LABELS={"Name","Description","Parent Category","Structural","Default Value","Model Type","Model type","Model ID","Attachment","Filename","File Size","Pack Quantity","Primary","Part","Category","Template","Manufacturer","Supplier","Copy Category Parameters","Initial Stock","Initial Supplier"}
CHOICES=MODELS|{"","True","False","build.build","order.purchaseorder","order.returnorder","order.salesorder","order.salesordershipment","order.transferorder","stock.stocklocation","build","purchaseorder","returnorder","salesorder","salesordershipment","transferorder"}
ERRORS={"Invalid choice","This field is required.","This field may not be blank.",'Invalid pk "2147483647" - object does not exist.',"You cannot make this part category structural because some parts are already assigned to it!"}
REDACTED="[REDACTED]"

def literal(value, allowed):
    return value if isinstance(value,str) and value in allowed else REDACTED

def metadata_field(value):
    p2.require(isinstance(value,dict),"metadata-field")
    result={}
    for key,allowed in (("type",TYPES),("model",MODELS),("api_url",API_PATHS),("label",LABELS),("pk_field",{"pk","id"})):
        if key in value:
            result[key]=None if value[key] is None else literal(value[key],allowed)
    for key in ("required","read_only","allow_null","allow_blank"):
        if key in value:
            p2.require(type(value[key]) is bool,"metadata-boolean")
            result[key]=value[key]
    for key in ("default","max_length","min_length","min_value","max_value"):
        if key in value:
            v=value[key]
            result[key]=v if v is None or type(v) in (bool,int,float) else literal(v,CHOICES)
    if "choices" in value:
        p2.require(isinstance(value["choices"],list),"metadata-choices")
        result["choices"]=[]
        for item in value["choices"]:
            p2.require(isinstance(item,dict) and "value" in item,"metadata-choice")
            v=item["value"]
            result["choices"].append(v if v is None or type(v) in (bool,int,float) else literal(v,CHOICES))
    return result

def metadata_projection(body,fields):
    p2.require(isinstance(body,dict) and isinstance(body.get("actions"),dict),"metadata-actions")
    result={}
    for verb,descriptors in body["actions"].items():
        p2.require(verb in p2.METHODS and isinstance(descriptors,dict),"metadata-verb")
        result[verb]={name:metadata_field(descriptors[name]) for name in fields if name in descriptors}
    return result

def error_projection(body):
    p2.require(isinstance(body,dict),"error-body")
    result={}
    for key in ("parent","structural","non_field_errors"):
        if key in body:
            p2.require(isinstance(body[key],list),"error-list")
            result[key]=[literal(v,ERRORS) for v in body[key]]
    p2.require(bool(result),"error-fields")
    return result

def category_page(body,base):
    p2.require(isinstance(body,dict) and isinstance(body.get("results"),list) and type(body.get("count")) is int,"category-page")
    allowed={"P2 root","P2 other","P2 root/P2 child","P2 other/P2 child","P2 child"}
    rows=[]
    for row in body["results"]:
        p2.require(isinstance(row,dict) and type(row.get("pk")) is int,"category-row")
        rows.append({"pk":row["pk"],"pathstring":literal(row.get("pathstring"),allowed)})
    next_query=None
    if body.get("next"):
        u=urlsplit(urljoin(base+"/",body["next"])); b=urlsplit(base)
        p2.require(u.scheme==b.scheme and u.netloc==b.netloc and u.path=="/api/part/category/" and not u.fragment,"next-origin")
        pairs=parse_qsl(u.query,keep_blank_values=True)
        allow={"cascade":"true","search":"P2","limit":"2","offset":"2","ordering":"name"}
        p2.require(len(pairs)==len(dict(pairs)) and all(allow.get(k)==v for k,v in pairs),"next-query")
        next_query=dict(pairs)
    return {"count":body["count"],"results":rows,"next_query":next_query,"previous_present":body.get("previous") is not None}

def shape(res):
    try:
        body=res.json()
    except ValueError:
        return {"status":res.status_code,"shape":"empty" if not res.content else "non-json"}
    if isinstance(body,list):
        return {"status":res.status_code,"shape":"array","length":len(body)}
    if isinstance(body,dict):
        result={"status":res.status_code,"shape":"object"}
        if type(body.get("count")) is int:
            result["count"]=body["count"]
        if isinstance(body.get("actions"),dict):
            result["actions"]=sorted(k for k in body["actions"] if k in p2.METHODS)
        return result
    return {"status":res.status_code,"shape":"scalar"}

def run():
    task8=p2.sanitizer()
    core=task8.load_core()
    ids=p2.read_json(Path(os.environ["RUNNER_TEMP"])/"p2-ids.json")
    p2.validate_bindings(ids)
    output=ROOT/".upstream/p2-supplement-candidates"
    output.mkdir(parents=True,exist_ok=False,mode=0o700)
    actors={a:core.client() for a in ("superuser","readonly","restricted")}
    for a,client in actors.items():
        task8.login(core,client,"p2-"+("admin" if a=="superuser" else a))
    hashes={}
    def save(cid,observation):
        p2.require(cid not in hashes,"duplicate-probe")
        record={"id":cid,"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"source":"github-actions-"+os.environ["GITHUB_RUN_ID"],"review_status":"Pending review","observation":observation}
        secrets=[core.PASSWORD,*[c.value for cl in actors.values() for c in cl.cookies]]
        path=output/(cid+".json")
        with path.open("x",encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(record,secrets))
        hashes[cid]=sha256(path.read_bytes()).hexdigest()
        print(cid+": recorded",flush=True)
    def observe(actor,method,path,body=None):
        client=actors[actor]
        response,_=core.exchange(client,method,path,body)
        return response
    before=p2.snapshot()
    for family,(route,key,fields) in FAMILIES.items():
        detail=route+str(ids[key])+"/"
        for suffix,path in (("collection",route),("detail",detail+"?context=true")):
            res=observe("superuser","OPTIONS",path)
            p2.require(res.status_code==200,"metadata-status")
            save("p2s-meta-"+family+"-"+suffix,{"path":path,"method":"OPTIONS","status":200,"actions":metadata_projection(res.json(),fields)})
        for actor in ("readonly","restricted"):
            query="?limit=2"
            if family in ("param","attachment"):
                query+="&model_type=part&model_id="+str(ids["part"])
            if family=="category-param":
                query+="&category="+str(ids["category"])
            for suffix,method,path in (("list","GET",route+query),("detail","GET",detail),("options","OPTIONS",detail)):
                res=observe(actor,method,path)
                p2.require(res.status_code in (200,403,404),"actor-status")
                save("p2s-actor-"+family+"-"+actor+"-"+suffix,{"actor":actor,"method":method,"path":path,**shape(res)})
    res=observe("superuser","GET","/api/part/category/?cascade=true&search=P2&limit=2&offset=0&ordering=name")
    p2.require(res.status_code==200,"category-page-status")
    save("p2s-category-page-text",category_page(res.json(),core.BASE))
    cat="/api/part/category/"
    root=cat+str(ids["category"])+"/"
    child=next(row["id"] for row in before["categories"] if row["name"]=="P2 child")
    for cid,method,path,body in (
        ("invalid-parent","POST",cat,{"name":"P2 denied","description":"P2 synthetic","parent":2147483647}),
        ("descendant-cycle","PATCH",root,{"parent":child}),
        ("structural-with-part","PATCH",root,{"structural":True}),
    ):
        snapshot=p2.snapshot()
        res=observe("superuser",method,path,body)
        p2.require(res.status_code==400 and p2.snapshot()==snapshot,"category-negative-state")
        save("p2s-category-"+cid,{"method":method,"path":path,"status":400,"errors":error_projection(res.json()),"scoped_snapshot_unchanged":True})
    for cid,target in (("move",ids["other"]),("restore",ids["category"])):
        path=cat+str(child)+"/"
        res=observe("superuser","PATCH",path,{"parent":target})
        p2.require(res.status_code==200,"category-move-status")
        after=p2.snapshot()
        row=next(row for row in after["categories"] if row["id"]==child)
        p2.require(row["parent_id"]==target and after["counts"]==before["counts"],"category-move-state")
        save("p2s-category-"+cid,{"method":"PATCH","path":path,"status":200,"parent":target,"pathstring":literal(res.json().get("pathstring"),{"P2 root/P2 child","P2 other/P2 child"})})
    p2.require(p2.snapshot()==before,"supplement-final-state")
    expected={"p2s-meta-"+f+"-"+s for f in FAMILIES for s in ("collection","detail")}
    expected|={"p2s-actor-"+f+"-"+a+"-"+s for f in FAMILIES for a in ("readonly","restricted") for s in ("list","detail","options")}
    expected|={"p2s-category-"+s for s in ("page-text","invalid-parent","descendant-cycle","structural-with-part","move","restore")}
    p2.require(set(hashes)==expected,"supplement-completeness")
    (output.parent/"p2-supplement-digest.json").write_text(json.dumps({"upstream_sha":p2.PIN,"head_sha":os.environ["GITHUB_SHA"],"count":len(hashes),"sha256":hashes},sort_keys=True,indent=2)+"\n")
    print("Validated "+str(len(hashes))+" supplemental observations.",flush=True)

if __name__=="__main__":
    try:
        run()
    except Exception as exc:
        print("P2 supplemental diagnostic: "+p2.failure_code(exc),flush=True)
        raise SystemExit("Supplemental discovery incomplete; no raw payloads printed.")

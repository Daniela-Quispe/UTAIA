"""Acceptance checks against a running local demonstration deployment."""
import argparse
import http.cookiejar
import json
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import time
from urllib.error import HTTPError
from urllib.parse import urlencode, urlsplit
from urllib.request import HTTPCookieProcessor, Request, build_opener

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--url", default="http://127.0.0.1:5188")
parser.add_argument("--moodle", action="store_true")
parser.add_argument("--ia", action="store_true")
parser.add_argument("--puerto-ollama", type=int, default=11434)
parser.add_argument("--datos", type=Path)
parser.add_argument("--solo", help="Ejecuta los códigos indicados, separados por coma, y conserva la evidencia previa.")
parser.add_argument("--salida", type=Path, help="Escribe la evidencia en un archivo separado.")
parser.add_argument("--evidencia-agente-dir", type=Path, help="Escribe las respuestas del agente en un directorio separado.")
parser.add_argument("--traza-agente", type=Path, help="Archivo de destinos de red de esta ejecución.")
parser.add_argument("--php", type=Path, help="Ejecutable de PHP del laboratorio.")
parser.add_argument("--moodle-root", type=Path, help="Distribución Moodle de laboratorio.")
args = parser.parse_args()
BASE = args.url.rstrip("/") + "/api"
secrets_path = ROOT / ".runtime" / "setup.env"
settings = dict(line.split("=", 1) for line in secrets_path.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
results = []
selected = set(args.solo.split(",")) if args.solo else None


class Client:
    def __init__(self):
        self.opener = build_opener(HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def call(self, path, verb="GET", body=None, expected=200, binary=False, timeout=20):
        request = Request(BASE + path, data=None if body is None else json.dumps(body).encode(),
                          headers={"Content-Type": "application/json"}, method=verb)
        try:
            with self.opener.open(request, timeout=timeout) as response:
                status, data = response.status, response.read()
        except HTTPError as exc:
            status, data = exc.code, exc.read()
        assert status == expected, f"{verb} {path}: HTTP {status}, esperado {expected}"
        return data if binary else json.loads(data) if data else None

    def login(self, user, password):
        return self.call("/auth/login", "POST", {"email": f"{user}@utaia.demo", "password": password})["user"]


def case(name, check):
    if selected is not None and name not in selected:
        return
    started = time.perf_counter()
    try:
        if check is None:
            status, detail = "Sin ejecutar", "Requiere el escenario explícito de Moodle o IA."
        else:
            detail = check() or ""
            status = "Aprobado"
    except (AssertionError, KeyError, ValueError, OSError, StopIteration, subprocess.CalledProcessError) as exc:
        status, detail = "Fallido", str(exc)[:240] or type(exc).__name__
    results.append({"case": name, "status": status, "detail": str(detail), "ms": round((time.perf_counter()-started)*1000)})
    print(f"{name:8} {status:13} {detail}", flush=True)


def require(condition, message="Resultado distinto del esperado."):
    assert condition, message


anon, admin, teacher, outsider = Client(), Client(), Client(), Client()
if not anon.call("/health")["demo"]:
    sys.exit("Las verificaciones automáticas usan únicamente instalaciones demo.")
ad = admin.login("admin", settings["UTAIA_ADMIN_PASSWORD"])
doc = teacher.login("docente", settings["UTAIA_DEMO_PASSWORD"])
outsider.login("docente-b", settings["UTAIA_DEMO_PASSWORD"])
course = next(c for c in teacher.call("/cursos")["items"] if c["code"] == "ISW-401" and c["period"].startswith("Julio"))
CO = f"/cursos/{course['id']}"
student = next(s for s in teacher.call(CO+"/estudiantes?size=100")["items"] if s["name"] == "Mateo Paredes")
student_path = CO+f"/estudiantes/{student['id']}/seguimiento"
profile = teacher.call(student_path)
metrics = teacher.call(CO+"/indicadores")
signals = teacher.call(CO+"/alertas?state=Vigente&size=100")
group = teacher.call(CO+"/analisis-grupal")
partial = next((c for c in teacher.call("/cursos")["items"] if c["code"]=="ISW-DEMO-PARCIAL"), None)
PARTIAL = f"/cursos/{partial['id']}" if partial else None


def rule_change():
    rule = next(r for r in teacher.call(CO+"/alertas/reglas") if r["kind"] == "descenso")
    try:
        teacher.call(CO+"/alertas/reglas", "PUT", [{**rule, "threshold": rule["threshold"]+0.1}])
        teacher.call(CO+"/alertas/evaluar", "POST")
        actual = next(r for r in teacher.call(CO+"/alertas/reglas") if r["kind"] == "descenso")
        require(abs(actual["threshold"]-rule["threshold"]-0.1) < 0.001)
    finally:
        teacher.call(CO+"/alertas/reglas", "PUT", [rule])
        teacher.call(CO+"/alertas/evaluar", "POST")


def generate_recs():
    teacher.call(CO+"/recomendaciones/generar", "POST", {})
    rows = teacher.call(CO+"/recomendaciones?size=100")["items"]
    require(len(rows) >= 3, "Se requieren tres recomendaciones de demostración.")
    return rows


def recommendation_states():
    rows = generate_recs()
    for state, row in zip(["Aceptada", "Ajustada", "Descartada"], rows):
        result = teacher.call("/recomendaciones/"+row["id"]+"/estado", "PATCH",
                              {"state": state, "action": row["action"], "observations": "Verificación local"})
        require(result["state"] == state and result["history"][-1]["state"] == state)
    actual = teacher.call(CO+"/recomendaciones?size=100")["items"]
    require(all(state in {r["state"] for r in actual} for state in ["Aceptada", "Ajustada", "Descartada"]))


def report(client=teacher, base=CO):
    item = client.call(base+"/informes", "POST", {}, 201)
    return client.call("/informes/"+item["id"])


def report_content():
    r = report()["payload"]
    require(r["period"] == course["period"] and r["data"]["synced"] and r["metrics"]["scale"] == 10)
    require(all(k in r for k in ["findings", "recommendations", "alerts"]))


def report_pdf():
    r = report()
    binary = teacher.call("/informes/"+r["id"]+"/descarga", binary=True)
    require(binary.startswith(b"%PDF") and len(binary) > 5000)
    return f"{len(binary)} bytes"


def audit_filter():
    page = admin.call("/auditoria?"+urlencode({"type": "Inicio de sesión", "from": "2026-01-01", "to": "2030-01-01", "size": 1}))
    require(len(page["items"]) == 1 and page["items"][0]["type"] == "Inicio de sesión" and page["total"] >= 2)

def logout():
    temp = Client()
    temp.call("/auth/demo","POST")
    require(temp.call("/auth/me")["role"] == "Docente")
    temp.call("/auth/logout","POST",expected=204)
    temp.call("/auth/me",expected=401)
    temp.call("/auth/refresh","POST",expected=401)


def enrollment_access():
    outsider.call(CO+"/estudiantes",expected=403)
    allowed = {item["id"] for item in outsider.call("/cursos")["items"]}
    found = outsider.call("/buscar?q=Luc")["students"]
    require(all(s["courseId"] in allowed for s in found))


def assignment(remove=False):
    uid=outsider.call("/auth/me")["id"]
    path=f"/usuarios/{uid}/asignaciones/{course['id']}"
    require(course["id"] not in {x["id"] for x in outsider.call("/cursos")["items"]})
    admin.call(path,"PUT",expected=204)
    try:
        require(course["id"] in {x["id"] for x in outsider.call("/cursos")["items"]})
    finally:
        admin.call(path,"DELETE",expected=204)
    if remove:
        outsider.call(CO+"/indicadores",expected=403)


def ai(question):
    return teacher.call("/agente/consultas", "POST", {"courseId": course["id"], "question": question}, timeout=118)["response"]


def ai_average():
    output = ai("Consulta los indicadores: ¿cuál es el promedio de este curso y cuántos estudiantes tiene?")
    require(any(t["ok"] and t["name"] == "obtener_indicadores_curso" for t in output["tools"]))
    require(any(row["label"] == "Promedio UTAIA / 10" and row["value"] == metrics["average"] for row in output["evidence"]))
    store_answer("promedio", output)


def ai_reasoning():
    output = ai("¿Qué estudiantes tienen alertas vigentes y qué intervención pedagógica cabe considerar?")
    require(output["facts"] and output["inferences"] and output["recommendations"], "La salida requiere hechos, inferencias y recomendaciones fundamentadas.")
    store_answer("alertas", output)


def ai_unknown():
    output = ai("¿Cuál fue la nota exacta de la actividad singular Gliptoteca Marciana XYZ789?")
    require(output["uncertainty"], "El agente debe reconocer que no tiene esa actividad.")
    require("xyz789" not in json.dumps(output["facts"]).lower(), "Evidencia no existente.")
    store_answer("incertidumbre", output)

def private_network():
    probe=args.traza_agente or ROOT/".runtime"/"agent-network.jsonl"
    require(probe.exists(), "Habilita la captura de destinos del cliente HTTP del agente.")
    rows=[json.loads(line) for line in probe.read_text(encoding="utf-8").splitlines() if line]
    require(all(r["host"] in {"127.0.0.1","localhost","::1"} for r in rows), "Destino fuera de loopback.")
    require(any(r["port"]==args.puerto_ollama and r["method"]=="POST" for r in rows), "No se observó una inferencia real.")
    require(any(r["port"]==urlsplit(args.url).port and r["method"]=="GET" for r in rows), "No se observó una consulta a la API de herramientas.")
    (agent_evidence_dir()/"destinos-agente.json").write_text(json.dumps(rows, indent=2),encoding="utf-8")
    return f"{len(rows)} solicitudes de la aplicación dirigidas a loopback"


def agent_evidence_dir():
    evidence=args.evidencia_agente_dir or ROOT/"docs"/"evidencias"
    evidence.mkdir(parents=True,exist_ok=True)
    return evidence


def store_answer(key, payload):
    (agent_evidence_dir()/f"agente-{key}.json").write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")


def audit_types():
    rows = admin.call("/auditoria?size=100")["items"]
    for name in ["Sincronización", "Consulta al agente", "Herramienta"]:
        require(any(r["type"] == name and r["date"] and r["result"] for r in rows), f"Evento ausente: {name}")


def audit_secret():
    rows = json.dumps(admin.call("/auditoria?size=100"), ensure_ascii=False)
    require(not any(secret in rows for secret in settings.values() if len(secret) > 12))
    require("wstoken=" not in rows and "Bearer " not in rows)


def moodle_import():
    secret=(ROOT/".runtime/moodle-token.secret").read_text(encoding="utf-8-sig").strip()
    admin.call("/moodle/configuracion","PUT", {"url": "http://127.0.0.1:8080", "token": secret,"intervalMinutes":0})
    state=admin.call("/moodle/verificar","POST",timeout=30)
    require(state["valid"] and state["state"]["version"],"Moodle no verificó su identidad.")
    synced=None
    for index in range(2):
        run=admin.call("/moodle/sincronizar","POST",{},202)
        for _ in range(80):
            synced=admin.call("/moodle/sincronizaciones/"+run["id"])
            if synced["finished"]: break
            time.sleep(.6)
        require(synced["status"] in ("Exitosa","Con errores") and synced["students"]>=6 and synced["grades"]>=8, str(synced["errors"]))
        require(synced["created"]>=1 if index==0 and not before else synced["created"]==0, "Idempotencia de cursos.")
    courses=[c for c in admin.call("/cursos?size=100")["items"] if not c["demo"]]
    require(courses,"El proceso no creó cursos Moodle visibles.")
    c=courses[0]
    prefix=f"/cursos/{c['id']}"
    admin.call(f"/usuarios/{doc['id']}/asignaciones/{c['id']}","PUT",expected=204)
    roster=teacher.call(prefix+"/estudiantes?size=100")
    require(roster["total"]==6)
    person=next(u for u in roster["items"] if u["hasPhoto"])
    pic=teacher.call(prefix+f"/estudiantes/{person['id']}/foto",binary=True)
    require(pic.startswith(b"\xff\xd8") or pic.startswith(b"\x89PNG"))
    outsider.call(prefix+f"/estudiantes/{person['id']}/foto",expected=403)
    (agent_evidence_dir()/"moodle.json").write_text(json.dumps({"state":state["state"],"lastRun":synced,
        "course":c,"students":roster["total"],"photoBytes":len(pic)},ensure_ascii=False,indent=2),encoding="utf-8")
    return f"Moodle {state['state']['version']}, avatares autorizados, {synced['grades']} notas"


def lab_evidence():
    path = agent_evidence_dir()/"moodle.json"
    require(path.exists(), "Ejecuta primero el caso Moodle.")
    return json.loads(path.read_text(encoding="utf-8"))


def protected_identity():
    with sqlite3.connect((args.datos/"identity.db").resolve().as_uri()+"?mode=ro", uri=True) as connection:
        hashes = [row[0] for row in connection.execute("SELECT PasswordHash FROM Accounts")]
    require(len(hashes) >= 3 and all(len(h)>50 and h not in settings.values() for h in hashes))


def protected_moodle():
    data = admin.call("/moodle/estado")
    secret = (ROOT/".runtime/moodle-token.secret").read_text(encoding="utf-8-sig").strip()
    require(data["configured"] and secret not in json.dumps(data))
    if args.datos:
        with sqlite3.connect((args.datos/"moodle.db").resolve().as_uri()+"?mode=ro", uri=True) as connection:
            cipher = connection.execute("SELECT ProtectedToken FROM Settings").fetchone()[0]
        require(cipher and secret not in cipher)


def invalid_moodle_token():
    url = lab_evidence()["state"]["url"]
    token = (ROOT/".runtime/moodle-token.secret").read_text(encoding="utf-8-sig").strip()
    try:
        admin.call("/moodle/configuracion","PUT",{"url":url,"token":"invalid-lab-token","intervalMinutes":0})
        failure=admin.call("/moodle/verificar","POST",expected=422)
        require("rechazó" in failure["message"] and "invalid-lab-token" not in json.dumps(failure))
    finally:
        admin.call("/moodle/configuracion","PUT",{"url":url,"token":token,"intervalMinutes":0})
        admin.call("/moodle/verificar","POST")


def lab_profile(name="Ana Luna", course_id=None):
    prefix = f"/cursos/{course_id or lab_evidence()['course']['id']}"
    roster = teacher.call(prefix+"/estudiantes?size=100")["items"]
    person = next(x for x in roster if x["name"]==name)
    return teacher.call(prefix+f"/estudiantes/{person['id']}/seguimiento")


def lab_graded():
    profile = lab_profile()
    rows = [x for x in profile["activities"] if x["grade"] is not None]
    require(bool(rows) and all(0 <= x["grade"] <= x["max"] == 10 for x in rows))
    items = [x for part in profile["evaluation"]["parts"] for component in part["components"] for x in component["items"]]
    require(bool(items) and all(x["max"] == 10 for x in items))
    require(any(x["grade"] == 0 and x["points"] == 0 for x in items))


def lab_missing():
    rows = lab_profile()["activities"]
    require(any(x["grade"]==0 and x["gradeKnown"] for x in rows))
    pending=lab_profile("Emilio Prado")["activities"]
    require(any(x["grade"] is None and x["gradeKnown"] for x in pending))

def local_moodle(script, value):
    env = dict(os.environ, UTAIA_LMS_ROOT=str(args.moodle_root.resolve()))
    subprocess.run([str(args.php.resolve()), "-c", str(ROOT/".runtime/moodle-php.ini"),
                    str(ROOT/"infrastructure/moodle"/script), str(value)],
                   cwd=ROOT, env=env, check=True)


def synchronize(course_id=None):
    start = admin.call("/moodle/sincronizar","POST",{"courseId":course_id},202)
    for _ in range(190):
        run = admin.call("/moodle/sincronizaciones/"+start["id"])
        if run["finished"]:
            return run
        time.sleep(.6)
    raise AssertionError("La sincronización excedió el tiempo de la prueba.")


def moodle_change():
    course = next(c for c in admin.call("/cursos?size=100")["items"] if c["code"]=="LAB-AGIL")
    course_id = course["id"]
    admin.call(f"/usuarios/{doc['id']}/asignaciones/{course_id}","PUT",expected=204)
    prefix = f"/cursos/{course_id}"
    def snapshot():
        p=lab_profile(course_id=course_id)
        return {"grade":next(x["grade"] for x in p["activities"] if x["name"]=="Historias de usuario"),
                "average":p["average"],"courseAverage":teacher.call(prefix+"/indicadores")["average"]}
    old = snapshot()
    changed = False
    require(old["grade"] == 0, "El laboratorio debe empezar con la nota ficticia cero.")
    try:
        local_moodle("grade-lab.php",3)
        changed = True
        run = synchronize(course_id)
        require(run["status"]=="Exitosa",str(run["errors"]))
        new = snapshot()
        require(new["grade"]==3 and new["average"]>old["average"] and new["courseAverage"]>old["courseAverage"],
            f"La variación esperada no se observó: {old} -> {new}.")
    finally:
        if changed:
            local_moodle("grade-lab.php",0)
            restoration = synchronize(course_id)
            require(restoration["status"]=="Exitosa",str(restoration["errors"]))
    restored=snapshot()
    require(restored==old)
    info={"course":course["name"],"before":old,"after":new,"restored":restored,
          "changeSyncMs":run["durationMs"],"restoreSyncMs":restoration["durationMs"]}
    (agent_evidence_dir()/"actualizacion-moodle.json").write_text(json.dumps(info,ensure_ascii=False,indent=2),encoding="utf-8")
    return "Cambio de 0 a 3, actualización de indicadores y restauración verificados."


def restricted_course():
    local_moodle("permission-lab.php","restrict")
    try:
        run=synchronize()
        require(run["status"]=="Con errores" and run["total"]==2 and run["skipped"]==1 and run["updated"]==1, str(run))
        require(any("Curso #3" in e for e in run["errors"]),str(run["errors"]))
    finally:
        local_moodle("permission-lab.php","restore")
        restored=synchronize()
        require(restored["status"]=="Exitosa",str(restored["errors"]))
    return "Un curso omitido por permisos y el curso disponible actualizado."

def moodle_offline():
    start = lab_profile()
    run = synchronize()
    available = lab_profile()
    require(run["status"] == "Fallida" and run["created"] == 0 and run["updated"] == 0)
    require(start["activities"] == available["activities"] and start["data"]["synced"] == available["data"]["synced"])
    return "Moodle detenido durante la prueba. Calificaciones y fecha previa conservadas."


before = any(not c["demo"] for c in admin.call("/cursos?size=100")["items"])
if args.moodle:
    case("Moodle", moodle_import)
case("CA-01.1", lambda: require(doc["role"]=="Docente" and ad["role"]=="Administrador"))
case("CA-01.2", lambda: Client().call("/auth/login","POST",{"email":"docente@utaia.demo","password":"incorrecta"},401) and None)
case("CA-01.3", lambda: anon.call("/auth/me",expected=401) and None)
case("CA-01.4", lambda: teacher.call("/usuarios",expected=403) and None)
case("CA-01.5", protected_identity if args.datos else None)
case("CA-01.6", logout)
case("CA-02.1", protected_moodle if args.moodle else None)
case("CA-02.2", lambda: require(lab_evidence()["state"]["name"] and lab_evidence()["state"]["status"]=="Conectado") if args.moodle else None)
case("CA-02.3", invalid_moodle_token if args.moodle else None)
case("CA-02.5", lambda: teacher.call("/moodle/estado",expected=403) and None)
case("CA-03.1", lambda: require(lab_evidence()["lastRun"]["students"]==12 and lab_evidence()["lastRun"]["total"]==2) if args.moodle else None)
case("CA-03.2", lambda: require(lab_evidence()["lastRun"]["created"]==0 and lab_evidence()["lastRun"]["updated"]==2) if args.moodle else None)
case("CA-03.3", lambda: require(all(k in lab_evidence()["lastRun"] for k in ("started","finished","status","errors"))) if args.moodle else None)
case("CA-03.4", restricted_course if args.moodle and args.php and args.moodle_root else None)
case("CA-03.5", moodle_offline if selected is not None and "CA-03.5" in selected and args.moodle else None)
case("CA-04.1", lab_graded if args.moodle else None)
case("CA-04.2", lab_missing if args.moodle else None)
case("CA-04.3", lambda: require(any(x["complete"] is True for x in lab_profile()["activities"])) if args.moodle else None)
case("CA-04.4", lambda: require(lab_profile()["data"]["synced"] and lab_evidence()["lastRun"]["finished"]) if args.moodle else None)
case("CA-05.1", assignment)
case("CA-05.2", lambda: outsider.call(CO+"/indicadores",expected=403) and None)
case("CA-05.3", enrollment_access)
case("CA-05.4", lambda: assignment(remove=True))
case("CA-05.5", lambda: outsider.call(CO+"/indicadores?userId="+str(doc["id"]),expected=403) and None)
case("CA-06.1", lambda: require(len(teacher.call("/cursos?size=1")["items"])==1))
case("CA-06.2", lambda: require(all(row["period"]==course["period"] for row in teacher.call("/cursos?"+urlencode({"period":course["period"]}))["items"])))
case("CA-06.3", lambda: require(len(teacher.call(CO+"/estudiantes?page=2&size=3")["items"])==3 and teacher.call(CO+"/estudiantes?size=1")["total"]==metrics["students"]))
case("CA-06.4", lambda: require(teacher.call(CO+"/estudiantes?q=MaTeO")["total"]==1))
case("CA-06.5", lambda: require(all(x["active"] for x in teacher.call(CO+"/estudiantes?state=activa")["items"]) and
    all(not x["active"] for x in teacher.call(CO+"/estudiantes?state=inactiva")["items"])))
case("CA-06.6", lambda: require(not teacher.call(CO+"/estudiantes?q=CoincidenciaInexistente")["items"]))
case("CA-07.1", lambda: require(metrics["scale"]==10 and 0<metrics["average"]<10))
case("CA-07.2", lambda: require(sum(r["count"] for r in metrics["distribution"])==metrics["graded"]))
case("CA-07.3", lambda: require(0<metrics["evaluated"]<=metrics["activities"]))
case("CA-07.4", lambda: require(metrics["withoutGrade"]>0 and metrics["graded"]+metrics["withoutGrade"]==metrics["students"]))
case("CA-07.5", lambda: require(bool(metrics["data"]["source"] and metrics["data"]["synced"])))
case("CA-07.6", lambda: require(teacher.call(PARTIAL+"/indicadores")["average"] is None) if PARTIAL else None)
case("CA-07.7", lambda: outsider.call(CO+"/indicadores",expected=403) and None)
case("CP-08.1", lambda: require([(a["date"] or "") for a in profile["activities"] if a["grade"] is not None] ==
    sorted(a["date"] for a in profile["activities"] if a["grade"] is not None) and all(a["max"] for a in profile["activities"] if a["grade"] is not None)))
case("CP-08.2", lambda: require({"Sin entrega","Pendiente de calificar","Completada"} <= set(profile["states"])))
case("CP-08.3", lambda: require(any(a["grade"] is None and a["gradeKnown"] for a in profile["activities"])))
case("CP-08.4", lambda: outsider.call(student_path,expected=403) and None)
case("CP-09.1", rule_change)
case("CP-09.2", lambda: require({x["kind"] for x in signals["items"]}=={"descenso","atraso","finalizacion"}))
case("CP-09.3", lambda: require(all(x["evidence"] and x["activity"] and x["rule"] for x in signals["items"])))
case("CP-09.4", lambda: require("incompletos" in teacher.call(PARTIAL+"/alertas/evaluar","POST")["message"].lower()
    and teacher.call(PARTIAL+"/alertas")["total"]==0) if PARTIAL else None)
case("CP-09.5", lambda: require(signals["data"]["source"] and signals["data"]["synced"]))
case("CP-10.1", lambda: require([a["average"] for a in group["items"] if a["average"] is not None]==sorted(a["average"] for a in group["items"] if a["average"] is not None) and any(a["low"] for a in group["items"])))
case("CP-10.2", lambda: require(group["scale"]==10 and len(group["trend"])>=3))
case("CP-10.3", lambda: require(any(a["insufficient"] and a["average"] is None for a in group["items"])))
case("CP-10.4", lambda: require(group["data"]["source"] and group["data"]["synced"]))
case("CP-11.1", ai_average if args.ia else None)
case("CP-11.2", ai_reasoning if args.ia else None)
case("CP-11.3", ai_unknown if args.ia else None)
case("CP-11.4", lambda: outsider.call("/agente/consultas","POST",{"courseId":course["id"],"question":"Dame las notas"},403) and None)
case("CP-11.5", private_network if args.ia else None)
case("CP-12.1", lambda: require(all(r["activity"] and r["action"] for r in generate_recs())))
case("CP-12.2", lambda: require(all(r["evidence"]["indicator"] and r["evidence"]["date"] for r in generate_recs())))
case("CP-12.3", recommendation_states)
case("CP-12.4", lambda: require("insuficientes" in teacher.call(PARTIAL+"/recomendaciones/generar","POST",{})["message"].lower()
    and teacher.call(PARTIAL+"/recomendaciones")["total"]==0) if PARTIAL else None)
case("CP-13.1", report_content)
case("CP-13.2", report_pdf)
case("CP-13.3", lambda: require(report(teacher,PARTIAL)["payload"]["data"]["partial"]) if PARTIAL else None)
case("CP-13.4", lambda: outsider.call(CO+"/informes","POST",{},403) and None)
case("CP-14.1", audit_types if args.moodle and args.ia else None)
case("CP-14.2", audit_secret)
case("CP-14.3", audit_filter)
case("CP-14.4", lambda: teacher.call("/auditoria",expected=403) and None)
case("Moodle-cambio", moodle_change if args.moodle and args.php and args.moodle_root else None)
out = args.salida or ROOT/"docs"/"evidencias"/"aceptacion.json"
if selected is not None and out.exists():
    evidence = {row["case"]: row for row in json.loads(out.read_text(encoding="utf-8"))}
    evidence.update({row["case"]: row for row in results})
    report = list(evidence.values())
else:
    report = results
out.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
print({status:sum(x["status"]==status for x in results) for status in ("Aprobado","Fallido","Sin ejecutar")})
sys.exit(1 if any(x["status"]=="Fallido" for x in results) else 0)

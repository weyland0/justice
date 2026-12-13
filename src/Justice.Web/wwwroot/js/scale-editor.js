"use strict";
for (const form of document.querySelectorAll(".scale-editor")) {
    const state = JSON.parse(form.querySelector(".definition-initial").textContent);
    const root = form.querySelector(".editor-content");
    const button = (label, action) => { const b = document.createElement("button"); b.type = "button"; b.className = "button secondary"; b.textContent = label; b.onclick = action; return b; };
    const field = (parent, label, value, onChange, type = "text") => {
        const l = document.createElement("label"); l.textContent = label; const i = document.createElement("input"); i.type = type; i.value = value; i.required = true;
        if (type === "number") { i.min = "0.0001"; i.step = "0.0001"; }
        i.oninput = () => onChange(i.value); l.append(i); parent.append(l);
    };
    const combinations = () => state.attributeDefinitions.reduce((rows, a) => rows.flatMap(row => a.values.map(v => ({ ...row, [a.code]: v.code }))), [{}]);
    const key = a => JSON.stringify(Object.entries(a).sort(([a], [b]) => a.localeCompare(b)));
    const refreshRules = () => { const old = new Map(state.rules.map(r => [key(r.attributes), r.coefficient])); state.rules = combinations().map(attributes => ({ attributes, coefficient: old.get(key(attributes)) || "1" })); render(); };
    const render = () => {
        root.replaceChildren(); field(root, "Название шкалы", state.name, v => state.name = v);
        for (const a of state.attributeDefinitions) {
            const box = document.createElement("fieldset"); const legend = document.createElement("legend"); legend.textContent = "Атрибут сложности"; box.append(legend);
            field(box, "Код (латиница, цифры, подчёркивание)", a.code, v => a.code = v); field(box, "Название", a.name, v => a.name = v);
            for (const v of a.values) { const row = document.createElement("div"); row.className = "fields"; field(row, "Код значения", v.code, x => v.code = x); field(row, "Название значения", v.name, x => v.name = x); row.append(button("Удалить значение", () => { a.values = a.values.filter(x => x !== v); render(); })); box.append(row); }
            box.append(button("Добавить значение", () => { a.values.push({ code: "", name: "" }); render(); }));
            box.append(button("Удалить атрибут", () => { state.attributeDefinitions = state.attributeDefinitions.filter(x => x !== a); render(); })); root.append(box);
        }
        root.append(button("Добавить атрибут", () => { state.attributeDefinitions.push({ code: "", name: "", values: [{ code: "", name: "" }] }); render(); }));
        root.append(button("Обновить сочетания", refreshRules));
        const help = document.createElement("p"); help.textContent = "После изменения кодов или значений обновите сочетания и проверьте коэффициенты каждого правила."; root.append(help);
        for (const rule of state.rules) { const label = Object.entries(rule.attributes).map(([k, v]) => `${k}: ${v}`).join(", "); field(root, label, rule.coefficient, v => rule.coefficient = v, "number"); }
    };
    form.addEventListener("submit", () => { form.querySelector(".definition-json").value = JSON.stringify({ ...state, rules: state.rules.map(r => ({ ...r, coefficient: String(r.coefficient) })) }); });
    render();
}

"""Exercise the Razor assignment path against a seeded Justice HTTPS test host."""

import argparse
import http.cookiejar
import json
import os
import ssl
import urllib.error
import urllib.parse
import urllib.request
import uuid
from html import unescape
from html.parser import HTMLParser


class Forms(HTMLParser):
    def __init__(self, source):
        super().__init__(convert_charrefs=True)
        self.forms = []
        self.form = None
        self.select = None
        self.option = None
        self.feed(source)

    def handle_starttag(self, tag, attributes):
        attrs = dict(attributes)
        if tag == "form":
            self.form = {"action": attrs.get("action", ""), "inputs": {}, "options": {}}
            self.forms.append(self.form)
        if self.form is None:
            return

        if tag == "input" and attrs.get("type") == "hidden" and "name" in attrs:
            self.form["inputs"][attrs["name"]] = attrs.get("value", "")
        if tag == "select" and "name" in attrs:
            self.select = attrs["name"]
            self.form["options"][self.select] = []
        if tag == "option" and self.select is not None:
            self.option = [attrs.get("value", ""), ""]
            self.form["options"][self.select].append(self.option)

    def handle_data(self, text):
        if self.option is not None:
            self.option[1] += text

    def handle_endtag(self, tag):
        if tag == "option":
            self.option = None
        if tag == "select":
            self.select = None
        if tag == "form":
            self.form = None

    def find(self, *, handler=None, method_input=None):
        for form in self.forms:
            action_query = urllib.parse.urlsplit(form["action"]).query
            form_handler = urllib.parse.parse_qs(action_query).get("handler", [None])[0]
            if handler is not None and handler == form_handler:
                return form
            if method_input is not None and method_input in form["inputs"]:
                return form
        raise AssertionError(f"Форма {handler or method_input} отсутствует.")


class Client:
    def __init__(self, origin, context, cookies=False):
        self.origin = origin.rstrip("/")
        self.token = None
        handlers = [urllib.request.HTTPSHandler(context=context)]
        if cookies:
            handlers.append(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.opener = urllib.request.build_opener(*handlers)

    def request(self, path, *, data=None, json_data=None, status=200):
        url = urllib.parse.urljoin(self.origin + "/", path)
        assert urllib.parse.urlsplit(url).netloc == urllib.parse.urlsplit(self.origin).netloc
        assert urllib.parse.urlsplit(url).scheme == "https"
        headers = {}
        payload = None
        if data is not None:
            headers["Content-Type"] = "application/x-www-form-urlencoded"
            payload = urllib.parse.urlencode(data).encode("utf-8")
        if json_data is not None:
            headers["Content-Type"] = "application/json"
            payload = json.dumps(json_data, ensure_ascii=False).encode("utf-8")
        if self.token is not None:
            headers["Authorization"] = "Bearer " + self.token
        request = urllib.request.Request(url, data=payload, headers=headers)
        try:
            response = self.opener.open(request, timeout=15)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            result = response.read().decode("utf-8")
            assert response.status == status, f"Неверный HTTP-статус для {path}: {response.status}, ожидался {status}."
            return response.url, result

    def form(self, form, current_url, fields):
        target = urllib.parse.urljoin(current_url, form["action"] or current_url)
        return self.request(target, data={**form["inputs"], **fields})

    def sign_in_employee(self, login, password):
        _, body = self.request("/api/auth/login", json_data={"login": login, "password": password})
        session = json.loads(body)
        self.token = session["accessToken"]
        return session["user"]["id"]

    def tasks(self):
        _, body = self.request("/api/tasks")
        return json.loads(body)


def select(form, name, label):
    values = [value for value, text in form["options"][name] if label in text]
    assert len(values) == 1, f"Нет единственного пункта меню {name}: {label}."
    return values[0]


def verify(origin, context, password, review):
    manager = Client(origin, context, cookies=True)
    e1 = Client(origin, context)
    e3 = Client(origin, context)
    e1_id = e1.sign_in_employee("e1", password)
    e3_id = e3.sign_in_employee("e3", password)

    login_url, login_html = manager.request("/Login")
    login_form = Forms(login_html).find(method_input="__RequestVerificationToken")
    manager.form(login_form, login_url, {"Input.Login": "m1", "Input.Password": password})

    tasks_url, html = manager.request("/Manager/Tasks")
    form = Forms(html).find(handler="Assign")
    assert select(form, "Input.EmployeeId", "(e1)") == e1_id
    assert e3_id not in {value for value, _ in form["options"]["Input.EmployeeId"]}
    option_id = select(form, "Input.ScaleOptionId", "1,5")
    unique = uuid.uuid4().hex[:8]
    title = f"Т-03 · {unique}"
    fields = {
        "Input.EmployeeId": e1_id,
        "Input.ScaleOptionId": option_id,
        "Input.Title": title,
        "Input.Description": "Сквозная проверка назначения из браузера.",
        "Input.ExpectedResult": "Карточка со статусом «Назначена» и коэффициентом 1,5.",
    }
    details_url, details = manager.form(form, tasks_url, fields)
    assert "/Manager/TaskDetails/" in details_url and title in unescape(details)
    task, = [candidate for candidate in e1.tasks() if candidate["title"] == title]
    assert task["status"] == "Assigned" and task["coefficient"] == 1.5
    print("Т-03: веб-форма назначила задачу Е1, HTTPS API вернул Assigned и коэффициент 1,5.")

    too_long = "Т" * 201
    _, rejected_title = manager.form(form, tasks_url, {**fields, "Input.Title": too_long})
    assert "validation-summary-errors" in rejected_title and "200" in rejected_title
    assert all(candidate["title"] != too_long for candidate in e1.tasks())
    print("Т-03: название в 201 символ отклонено, задача не сохранена.")

    foreign_title = f"Чужой исполнитель · {unique}"
    _, rejected_employee = manager.form(form, tasks_url, {
        **fields,
        "Input.EmployeeId": e3_id,
        "Input.Title": foreign_title,
    })
    assert "validation-summary-errors" in rejected_employee
    assert all(candidate["title"] != foreign_title for candidate in e3.tasks())
    print("Т-03: назначение Е3 отклонено, задача не сохранена.")

    if review:
        task_path = "/api/tasks/" + task["id"]
        e1.request(task_path + "/timer", json_data={"action": "Start", "requestId": str(uuid.uuid4())})
        _, body = e1.request(task_path + "/timer", json_data={
            "action": "Finish",
            "requestId": str(uuid.uuid4()),
        })
        stopped = json.loads(body)
        e1.request(task_path + "/reports", json_data={
            "text": "Результат готов. Проверка приёмки из веб-приложения.",
            "link": None,
            "version": stopped["version"],
            "requestId": str(uuid.uuid4()),
        })
        details_url, details = manager.request(details_url)
        review_form = Forms(details).find(handler="Review")
        _, accepted_page = manager.form(review_form, details_url, {
            "Review.Comment": "Этап принят.",
            "Review.Decision": "Accept",
        })
        _, accepted = e1.request(task_path)
        assert json.loads(accepted)["status"] == "Accepted" and "Отчёт принят" in unescape(accepted_page)
        print("Т-06/Т-07: Е1 отправил отчёт через API, М1 принял его через веб-форму.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", required=True, help="Адрес HTTPS тестового хоста.")
    parser.add_argument("--ca-file", help="PEM сертификат тестового хоста или его УЦ.")
    parser.add_argument("--review", action="store_true", help="Проверить отправку и приёмку отчёта.")
    args = parser.parse_args()
    password = os.environ.get("JUSTICE_DEMO_PASSWORD")
    if not password:
        parser.error("Задайте JUSTICE_DEMO_PASSWORD паролем тестовых М1, Е1 и Е3.")
    context = ssl.create_default_context(cafile=args.ca_file)
    verify(args.url, context, password, args.review)


if __name__ == "__main__":
    main()

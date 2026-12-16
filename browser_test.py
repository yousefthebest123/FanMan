from playwright.sync_api import sync_playwright
import threading
from fanman import server, Manager, Simulator
s=server(Manager(Simulator()))
s.manager.tick()
threading.Thread(target=s.serve_forever,daemon=True).start()
with sync_playwright() as p:
    b=p.chromium.launch(headless=True)
    page=b.new_page(viewport={'width':1360,'height':900})
    page.on('pageerror',lambda e: print('ERROR',e))
    page.set_default_timeout(12000)
    page.goto(f'http://{s.host}/#{s.token}')
    page.wait_for_selector('.card')
    page.select_option("#metric","rpm")
    assert "Fan 1 RPM" in page.inner_text("#legend")
    page.click('#edit')
    page.select_option('#preset','Performance')
    page.click('#apply')
    page.wait_for_selector('.mode:has-text("Curve active")')
    page.click('#fault')
    page.wait_for_selector('#fault:has-text("Clear RPM gap")')
    with s.lock:
        for _ in range(6):
            s.manager.tick()
    page.wait_for_selector('#warning')
    page.click('#fault')
    page.wait_for_selector('#warning',state='hidden')
    page.click('#auto')
    page.wait_for_selector('.mode:has-text("Monitoring")')
    with page.expect_download() as d:page.locator('.download').first.click()
    print(d.value.suggested_filename)
    page.set_viewport_size({'width':390,'height':844})
    for name in ['overview','studio','log']:
        page.click('[data-tab='+name+']')
        assert page.evaluate('document.body.scrollWidth') <= 390
    page.click('#quit')
    page.wait_for_selector('text=Session ended',state='attached')

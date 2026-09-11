"""Exercise the actual slider event path with a native vehicle attached."""
import pygame as pg
import pytest
from kart_tuner.ui import Dashboard
from kart_tuner.model import Stats
from kart_tuner.controller import Input
from kart_tuner.scene import DEFAULT_SCENE
from kart_tuner.acceleration_check import crossing

pytestmark=pytest.mark.integration

def click_slider(app,value):
    app.draw()
    rect=app.sliders['acceleration']
    position=(round(rect.left+rect.w*value),rect.centery)
    pg.event.clear()
    # A fast click can arrive with down and up in the SAME poll. The previous
    # UI cleared dragging before reading the click position and lost the edit.
    pg.event.post(pg.event.Event(pg.MOUSEBUTTONDOWN,button=1,pos=position))
    pg.event.post(pg.event.Event(pg.MOUSEBUTTONUP,button=1,pos=position))
    app.events()
    assert app.stats.acceleration==value
    assert app.controller.stats.acceleration==value
    assert app.time==0

def test_slider_release_changes_native_acceleration_through_to_top_speed():
    app=Dashboard(Stats(),DEFAULT_SCENE,hidden=True)
    try:
        app.arena=True
        measurements=[]
        for value in (0.,1.):
            click_slider(app,value)
            app.inputs=Input(throttle=1)
            app.paused=False
            for _ in range(1200):app.tick(1/120)
            rows=app.record
            measurements.append((crossing(rows,40),crossing(rows,69),rows[-1]['speed_kph']))
        slow,fast=measurements
        assert slow[0]>3.4 and fast[0]<1.6
        assert slow[1]>6.5 and fast[1]<3.0
        assert abs(slow[2]-fast[2])<1.0
    finally:app.close()

def test_reset_applies_staged_values_and_camera_preserves_physics():
    app=Dashboard(Stats(),DEFAULT_SCENE,hidden=True)
    try:
        app.pending['acceleration']=1.
        app.action('reset')
        assert app.stats.acceleration==1.
        position=app.state.position.copy()
        app.action('camera');app.draw()
        assert app.camera_mode=='3d' and len(app.view3d.kart[0])>100
        assert (app.state.position==position).all()
        app.action('camera');app.draw()
        assert app.camera_mode=='top'
        assert (app.state.position==position).all()
    finally:app.close()

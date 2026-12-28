"""Small synthetic checks for the baked metre-space sun and atlas boundaries."""
import unittest

import numpy as np

import daylight


def triangle(z=2.):
    return np.array([[[-1,-1,z],[1,-1,z],[0,2,z]]],dtype='float32')


def cover(faces, origin=(0,0), axis=(1,0), span=(20,20), receiver=0):
    return daylight.silhouette(faces, origin, axis, span, (208,208), receiver, 4)


class LightTests(unittest.TestCase):
    def position(self, mask, x, y):
        rows, cols = np.indices(mask.shape)
        self.assertAlmostEqual(float(np.average(cols, weights=mask)), x, delta=.55)
        self.assertAlmostEqual(float(np.average(rows, weights=mask)), y, delta=.55)

    def test_projected_post_and_road_y_direction(self):
        self.position(cover(triangle()), 68.8, 116.8)
        self.position(cover(triangle(), span=(20,-20)), 68.8, 91.2)

    def test_turn_and_raise_receiver(self):
        self.position(cover(triangle(), axis=(0,1), receiver=1), 110.4, 121.6)
        self.position(cover(triangle(), origin=(2,3), receiver=2), 84, 74)

    def test_overlapping_faces_and_distant_geometry(self):
        single = cover(triangle())
        twice = cover(np.repeat(triangle(), 2, axis=0))
        self.assertTrue(np.all(twice >= single))
        self.assertLess(float(twice.sum()), float(single.sum())*1.12)
        self.assertFalse(cover(triangle(), origin=(135,-92)).any())

    def test_casters_skip_ground_paint(self):
        records = np.zeros((2,3,4), '<f4')
        records[0,:,:3] = triangle(.53)[0]
        records[1,:,:3] = triangle()[0]
        np.testing.assert_array_equal(daylight.casters(records.tobytes()), triangle())

    def test_backdrop_and_other_uv_tiles_are_unchanged(self):
        atlas = np.full((300,300,3),200,'uint8')
        daylight.bake(atlas,triangle(),(46,46,208,208),(0,0),(1,0),(20,20),0,(.5,.4,.25),4)
        self.assertTrue(np.all(atlas[:46] == 200) and np.all(atlas[:,254:] == 200))
        np.testing.assert_array_equal(atlas[163,115], [100,120,150])


if __name__ == '__main__':
    unittest.main()

"""Small synthetic checks for the baked metre-space sun and atlas boundaries."""
import unittest

import numpy as np

import cv2 as cv

import daylight
import relief
import materials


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


    def test_sloping_depth_buffer_overlaps_and_clipping(self):
        lower = np.array([[-2.,-2.,1.],[12.,-2.,8.],[-2.,12.,1.]],dtype='f4')
        upper = lower.copy()
        upper[:,2] = 3
        height = relief.height_buffer(np.array([lower,upper,lower*0]),8)
        self.assertAlmostEqual(height[0,0],3.)
        self.assertAlmostEqual(height[2,5],4.5)
        self.assertTrue(np.isneginf(height[-1,-1]))
        np.testing.assert_array_equal(height,relief.height_buffer(np.array([upper,lower]),8))

    def test_real_occluder_and_clear_sightline(self):
        # A roof shades the receiver below it, leaving the raised roof
        # and a separate object unobstructed. A vertical wall casts at noon
        # only when the light ray is tilted.
        floor = triangle(0.)
        roof = triangle(3.)
        roof[:,:,:2] *= 3.
        far = floor.copy()
        far[:,:,0] += 6.
        result = relief.obscured(np.concatenate([floor,roof,far]),(0,0),256,20.)
        np.testing.assert_array_equal(result,[[1.,1.,1.],[0.]*3,[0.]*3])
        wall = np.array([[[2.,-6.,0.],[2.,6.,0.],[2.,0.,8.]]],dtype='f4')
        both = np.concatenate([floor,wall])
        self.assertFalse(relief.obscured(both,(0,0),256,20.)[0].any())
        self.assertTrue(relief.obscured(both,(-1,0),256,20.)[0].all())

    def test_panorama_is_closed_and_matches_horizon(self):
        data = np.frombuffer(materials.sky_panorama(), np.uint8)
        sky = cv.imdecode(data, cv.IMREAD_COLOR).astype(int)
        self.assertEqual(sky.shape,(1024,2048,3))
        self.assertLess(float(np.mean(abs(sky[:,0]-sky[:,-1]))),2.)
        self.assertLessEqual(np.max(abs(sky[513:]-[217,208,194])),3)
        self.assertGreater(np.std(sky[364:425,:,2]),12.)


if __name__ == '__main__':
    unittest.main()
